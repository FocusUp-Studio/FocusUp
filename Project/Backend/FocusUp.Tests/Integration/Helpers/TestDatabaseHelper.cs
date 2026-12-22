using Microsoft.Data.Sqlite;

namespace FocusUp.Tests;

/// <summary>
/// Provides helper methods for creating,
/// initializing and cleaning the test database.
/// </summary>
public static class TestDatabaseHelper
{
    /// <summary>
    /// Each test process owns a temporary SQLite file.
    /// </summary>
    internal static readonly string ConnectionString = new SqliteConnectionStringBuilder
    {
        DataSource = Path.Combine(Path.GetTempPath(), $"focusup-tests-{Guid.NewGuid():N}.db"),
        ForeignKeys = true,
        Pooling = false
    }.ToString();

    private static readonly DatabaseConnection _db = DatabaseConnection.GetInstance(ConnectionString);
    private static bool initialized;

    public static DatabaseConnection Db
    {
        get
        {
            if (_db.GetConnection().DataSource != new SqliteConnectionStringBuilder(ConnectionString).DataSource)
                throw new InvalidOperationException("Expected an isolated FocusUp test database.");
            if (!initialized)
            {
                RunMigrations();
                initialized = true;
                AppDomain.CurrentDomain.ProcessExit += (_, _) =>
                {
                    _db.Close();
                    File.Delete(new SqliteConnectionStringBuilder(ConnectionString).DataSource);
                };
            }
            Clean();
            return _db;
        }
    }

    public static void RunMigrations()
    {
        var previous = Directory.GetCurrentDirectory();
        try
        {
            Directory.SetCurrentDirectory(AppContext.BaseDirectory);
            new FocusUp.Infrastructure.Data.DatabaseMigrationRunner(_db).Run();
        }
        finally { Directory.SetCurrentDirectory(previous); }
    }

    public static void Clean()
    {
        using var cmd = _db.GetConnection().CreateCommand();
        cmd.CommandText = "DELETE FROM User; DELETE FROM Badge;";
        cmd.ExecuteNonQuery();
    }

    public static int InsertBadge(Badge badge)
    {
        using var command = _db.GetConnection().CreateCommand();
        command.CommandText = """
            INSERT INTO Badge(name, description, rule_type, rule_value, rarity, primary_color, secondary_color)
            VALUES ($name, $description, $rule, $threshold, $rarity, $primary, $secondary)
            RETURNING id
            """;
        command.Parameters.AddWithValue("$name", badge.Name);
        command.Parameters.AddWithValue("$description", badge.Description);
        command.Parameters.AddWithValue("$rule", badge.RuleType.ToString());
        command.Parameters.AddWithValue("$threshold", badge.RuleValue);
        command.Parameters.AddWithValue("$rarity", badge.Rarity.ToString());
        command.Parameters.AddWithValue("$primary", badge.PrimaryColor);
        command.Parameters.AddWithValue("$secondary", badge.SecondaryColor);
        return Convert.ToInt32(command.ExecuteScalar());
    }

    public static int InsertUser()
    {
        var unique = Guid.NewGuid().ToString("N");

        var connection = _db.GetConnection();

        using var cmd = connection.CreateCommand();
        cmd.CommandText = """
        INSERT INTO User (username, email, password_hash)
        VALUES (@username, @email, @passwordHash);
        SELECT last_insert_rowid();
        """;

        cmd.Parameters.AddWithValue("@username", $"testuser_{unique}");
        cmd.Parameters.AddWithValue("@email", $"test_{unique}@example.com");
        cmd.Parameters.AddWithValue("@passwordHash", "hash");

        return Convert.ToInt32(cmd.ExecuteScalar());
    }
}
