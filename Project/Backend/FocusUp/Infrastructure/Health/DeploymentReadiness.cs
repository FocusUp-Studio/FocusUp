using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Data.Sqlite;

namespace FocusUp.Infrastructure.Health;

/// <summary>Bounded, read-only readiness probe. No configuration or user data is returned.</summary>
public sealed class DeploymentReadiness
{
    private readonly string _connectionString;
    private readonly string[] _migrationNames;
    private readonly string _metadataPath;

    public DeploymentReadiness(string connectionString, string migrationDirectory, string metadataPath)
    {
        var settings = new SqliteConnectionStringBuilder(connectionString)
        {
            Mode = SqliteOpenMode.ReadOnly,
            Pooling = false,
            DefaultTimeout = 1
        };
        _connectionString = settings.ToString();
        _migrationNames = Directory.Exists(migrationDirectory)
            ? Directory.GetFiles(migrationDirectory, "*.sql").Select(Path.GetFileName).OfType<string>().ToArray()
            : [];
        _metadataPath = metadataPath;
    }

    public IResult Check(HttpContext context)
    {
        context.Response.Headers.CacheControl = "no-store";
        try
        {
            if (_migrationNames.Length == 0)
                return Unavailable();
            using var database = new SqliteConnection(_connectionString);
            database.Open();
            using var command = database.CreateCommand();
            command.CommandTimeout = 1;
            command.CommandText = "SELECT script_name FROM SchemaMigrations";
            var applied = new HashSet<string>(StringComparer.Ordinal);
            using (var reader = command.ExecuteReader())
                while (reader.Read())
                    applied.Add(reader.GetString(0));
            if (!_migrationNames.All(applied.Contains))
                return Unavailable();

            // Verify the application's schema is readable, without reading personal data.
            command.CommandText = "SELECT 1 FROM User LIMIT 1";
            command.ExecuteScalar();

            var (revision, version) = BuildIdentity();
            return Results.Json(new { status = "ok", revision, version });
        }
        catch (Exception ex) when (ex is SqliteException or IOException or UnauthorizedAccessException
                                  or JsonException or InvalidOperationException or KeyNotFoundException)
        {
            return Unavailable();
        }
    }

    private (string Revision, string Version) BuildIdentity()
    {
        // A regular local build or source deployment can be healthy. It cannot satisfy a
        // digest-release smoke test, which requires a baked 40-character source revision.
        if (!File.Exists(_metadataPath))
        {
            var version = typeof(DeploymentReadiness).Assembly
                .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            return ("development", version?.Split('+')[0] ?? "development");
        }

        using var doc = JsonDocument.Parse(File.ReadAllText(_metadataPath));
        var revision = doc.RootElement.GetProperty("revision").GetString();
        var versionValue = doc.RootElement.GetProperty("version").GetString();
        if (revision is null || (revision != "development" && !Regex.IsMatch(revision, "^[0-9a-f]{40}$"))
            || versionValue is null || !Regex.IsMatch(versionValue, "^[A-Za-z0-9.+-]{1,80}$"))
            throw new InvalidOperationException("Invalid build metadata.");
        return (revision, versionValue);
    }

    private static IResult Unavailable() =>
        Results.Json(new { status = "unavailable" }, statusCode: StatusCodes.Status503ServiceUnavailable);
}
