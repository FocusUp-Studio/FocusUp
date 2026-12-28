using System.Text.Json;
using FocusUp.Infrastructure.Health;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;

namespace FocusUp.Tests.Http;

public sealed class CriticalReadinessBoundariesTests : IDisposable
{
    private readonly DirectoryInfo _temp = Directory.CreateTempSubdirectory("focusup-readiness-boundaries-");
    private string Migrations => Path.Combine(_temp.FullName, "migrations");
    private string Metadata => Path.Combine(_temp.FullName, "release.json");
    private string Database => Path.Combine(_temp.FullName, "test.sqlite");
    private string Connection => new SqliteConnectionStringBuilder { DataSource = Database, Pooling = false }.ToString();

    public void Dispose() => _temp.Delete(recursive: true);

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void MissingOrEmptyMigrationDirectoryCannotReportReady(bool createDirectory)
    {
        if (createDirectory)
            Directory.CreateDirectory(Migrations);
        var readiness = new DeploymentReadiness(Connection, Migrations, Metadata);
        AssertUnavailable(readiness);
        Assert.False(File.Exists(Database));
    }

    [Fact]
    public void MetadataMustBeWellFormedAndCannotDisclosePrivateValues()
    {
        Directory.CreateDirectory(Migrations);
        File.WriteAllText(Path.Combine(Migrations, "001.sql"), "-- migration fixture");
        using var connection = new SqliteConnection(Connection);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE User(id INTEGER);
            CREATE TABLE SchemaMigrations(script_name TEXT);
            INSERT INTO SchemaMigrations VALUES ('001.sql');
            """;
        command.ExecuteNonQuery();
        var readiness = new DeploymentReadiness(Connection, Migrations, Metadata);

        var validRevision = new string('b', 40);
        foreach (var value in new[]
        {
            JsonSerializer.Serialize(new { revision = (string?)null, version = "1.0.0" }),
            JsonSerializer.Serialize(new { revision = "private-fixture", version = "1.0.0" }),
            JsonSerializer.Serialize(new { revision = validRevision, version = (string?)null }),
            JsonSerializer.Serialize(new { revision = validRevision, version = "non public version" }),
            JsonSerializer.Serialize(new { revision = validRevision, version = new string('x', 81) }),
            JsonSerializer.Serialize(new { version = "1.0.0" }),
        })
        {
            File.WriteAllText(Metadata, value);
            AssertUnavailable(readiness);
        }

        File.WriteAllText(Metadata, JsonSerializer.Serialize(new { revision = "development", version = "1.0.0-beta.1" }));
        var result = Assert.IsAssignableFrom<IValueHttpResult>(readiness.Check(new DefaultHttpContext()));
        var payload = JsonSerializer.SerializeToElement(result.Value);
        Assert.Equal("development", payload.GetProperty("revision").GetString());
        Assert.Equal("1.0.0-beta.1", payload.GetProperty("version").GetString());

        command.CommandText = "DROP TABLE User;";
        command.ExecuteNonQuery();
        AssertUnavailable(readiness);
    }

    private static void AssertUnavailable(DeploymentReadiness readiness)
    {
        var context = new DefaultHttpContext();
        var result = readiness.Check(context);
        Assert.Equal(503, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);
        var body = JsonSerializer.SerializeToElement(Assert.IsAssignableFrom<IValueHttpResult>(result).Value);
        Assert.Equal("unavailable", body.GetProperty("status").GetString());
        Assert.Single(body.EnumerateObject());
        Assert.Equal("no-store", context.Response.Headers.CacheControl.ToString());
    }
}
