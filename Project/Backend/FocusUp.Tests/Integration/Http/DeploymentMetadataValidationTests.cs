using System.Text.Json;
using FocusUp.Infrastructure.Health;
using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;

namespace FocusUp.Tests.Http;

public sealed class DeploymentMetadataValidationTests
{
    public static TheoryData<string, string, bool> MetadataCases => new()
    {
        { new string('a', 40), "1.0.0-beta.1+7", true },
        { new string('0', 40), new string('A', 80), true },
        { "development", "development", true },
        { new string('a', 39), "1.0.0", false },
        { new string('A', 40), "1.0.0", false },
        { new string('a', 40) + "\n", "1.0.0", false },
        { new string('g', 40), "1.0.0", false },
        { new string('a', 40), string.Empty, false },
        { new string('a', 40), new string('A', 81), false },
        { new string('a', 40), "1.0.0\n", false },
        { new string('a', 40), "1.0.0_foo", false },
        { new string('a', 40), "1.0.0-é", false },
    };

    [Theory]
    [MemberData(nameof(MetadataCases))]
    public void EnforcesBoundedAsciiReleaseIdentity(string revision, string version, bool valid)
    {
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            File.WriteAllText(Path.Combine(directory.FullName, "001.sql"), "-- isolated test");
            var metadata = Path.Combine(directory.FullName, "release.json");
            File.WriteAllText(metadata, JsonSerializer.Serialize(new { revision, version }));
            var connectionString = $"Data Source={Path.Combine(directory.FullName, "test.sqlite")};Pooling=False";
            using var database = new SqliteConnection(connectionString);
            database.Open();
            using var command = database.CreateCommand();
            command.CommandText = "CREATE TABLE User(id INTEGER); CREATE TABLE SchemaMigrations(script_name TEXT); INSERT INTO SchemaMigrations VALUES ('001.sql');";
            command.ExecuteNonQuery();

            var result = new DeploymentReadiness(connectionString, directory.FullName, metadata).Check(new DefaultHttpContext());
            if (valid)
            {
                var identity = JsonSerializer.SerializeToElement(Assert.IsAssignableFrom<IValueHttpResult>(result).Value);
                Assert.Equal(revision, identity.GetProperty("revision").GetString());
                Assert.Equal(version, identity.GetProperty("version").GetString());
            }
            else
            {
                Assert.Equal(503, Assert.IsAssignableFrom<IStatusCodeHttpResult>(result).StatusCode);
            }
        }
        finally
        {
            directory.Delete(recursive: true);
        }
    }
}
