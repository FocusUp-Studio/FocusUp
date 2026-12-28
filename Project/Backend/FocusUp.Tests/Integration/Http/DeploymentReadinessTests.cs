using System.Net;
using System.Text.Json;
using FocusUp.Infrastructure.Health;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;

namespace FocusUp.Tests.Http;

public sealed class DeploymentReadinessTests
{
    [Fact]
    public async System.Threading.Tasks.Task PublicHealthReportsOnlySafeIdentityAndReadiness()
    {
        using var host = new ApiHost("Production");
        using var client = host.Client();
        var response = await client.GetAsync("/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("no-store", response.Headers.GetValues("Cache-Control").Single());
        var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;
        Assert.Equal("ok", json.GetProperty("status").GetString());
        Assert.False(string.IsNullOrWhiteSpace(json.GetProperty("version").GetString()));
        Assert.Equal("development", json.GetProperty("revision").GetString());
        Assert.Equal(3, json.EnumerateObject().Count());
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async System.Threading.Tasks.Task MissingDatabaseDoesNotCreateAFileAndReturnsUnavailable()
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            File.WriteAllText(Path.Combine(temp.FullName, "001.sql"), "-- test");
            string dbFile = Path.Combine(temp.FullName, "missing.sqlite");
            var readiness = new DeploymentReadiness($"Data Source={dbFile}", temp.FullName,
                Path.Combine(temp.FullName, "release.json"));
            var context = new DefaultHttpContext();
            context.Response.Body = new MemoryStream();
            // JSON result execution requires logging services; this test checks the typed status.
            var result = readiness.Check(context);
            var status = Assert.IsAssignableFrom<IStatusCodeHttpResult>(result);
            Assert.Equal(503, status.StatusCode);
            Assert.False(File.Exists(dbFile));
            Assert.Equal("no-store", context.Response.Headers.CacheControl.ToString());
            await System.Threading.Tasks.Task.CompletedTask;
        }
        finally { temp.Delete(recursive: true); }
    }

    [Fact]
    public async System.Threading.Tasks.Task MissingMigrationFailsAndValidBakedIdentityIsUsedOnceReady()
    {
        var temp = Directory.CreateTempSubdirectory();
        try
        {
            var migration = Path.Combine(temp.FullName, "001.sql");
            File.WriteAllText(migration, "-- test");
            string databasePath = Path.Combine(temp.FullName, "test.sqlite");
            string metadataPath = Path.Combine(temp.FullName, "release.json");
            string revision = new string('a', 40);
            File.WriteAllText(metadataPath, JsonSerializer.Serialize(new { revision, version = "1.2.3" }));
            string connectionString = $"Data Source={databasePath};Pooling=False";
            using var connection = new SqliteConnection(connectionString);
            connection.Open();
            using var command = connection.CreateCommand();
            command.CommandText = "CREATE TABLE User(id INTEGER); CREATE TABLE SchemaMigrations(script_name TEXT);";
            command.ExecuteNonQuery();
            var readiness = new DeploymentReadiness(connectionString, temp.FullName, metadataPath);
            var context = new DefaultHttpContext();
            var failed = Assert.IsAssignableFrom<IStatusCodeHttpResult>(readiness.Check(context));
            Assert.Equal(503, failed.StatusCode);
            command.CommandText = "INSERT INTO SchemaMigrations(script_name) VALUES ('001.sql')";
            command.ExecuteNonQuery();
            var result = readiness.Check(context);
            var success = Assert.IsAssignableFrom<IValueHttpResult>(result);
            var json = JsonSerializer.SerializeToElement(success.Value);
            Assert.Equal("ok", json.GetProperty("status").GetString());
            Assert.Equal(revision, json.GetProperty("revision").GetString());
            Assert.Equal("1.2.3", json.GetProperty("version").GetString());

            File.WriteAllText(metadataPath, "{ invalid: metadata }");
            var invalid = Assert.IsAssignableFrom<IStatusCodeHttpResult>(readiness.Check(context));
            Assert.Equal(503, invalid.StatusCode);
            await System.Threading.Tasks.Task.CompletedTask;
        }
        finally { temp.Delete(recursive: true); }
    }
}
