using FocusUp.Domain.Enums;
using FocusUp.Infrastructure.Data;
using FocusUp.Infrastructure.Repositories;
using Microsoft.Data.Sqlite;

namespace FocusUp.Tests.Repositories;

public class SchemaTests
{
    [Fact]
    public void BadgeRaritySurvivesRepositoryRoundTrip()
    {
        var repository = new BadgeRepository(TestDatabaseHelper.Db);
        var badge = new Badge("Round trip", "Repository test", BadgeRuleType.streak, 7,
            BadgeRarity.Rare, "#123456", "#FFFFFF");
        var id = repository.Insert(badge);
        Assert.Equal(BadgeRarity.Rare, repository.GetById(id)!.Rarity);
    }

    [Fact]
    public void MigrationsCanRunAgainWithoutLosingExistingData()
    {
        var db = TestDatabaseHelper.Db;
        int user = TestDatabaseHelper.InsertUser();
        TestDatabaseHelper.RunMigrations();
        var dir = Path.Combine(AppContext.BaseDirectory, "database", "migrations");
        Assert.Equal(1L + Directory.GetFiles(dir, "*.sql").Length, db.ExecuteScalar("SELECT COUNT(*) FROM SchemaMigrations"));
        Assert.Equal(1L, db.ExecuteScalar("SELECT COUNT(*) FROM User WHERE id=@id", "@id", user));
    }

    [Fact]
    public void FailedMigrationRollsBackAndIsNotRecorded()
    {
        var db = TestDatabaseHelper.Db;
        var temp = Directory.CreateTempSubdirectory();
        var previous = Environment.CurrentDirectory;
        try
        {
            var migrations = Directory.CreateDirectory(Path.Combine(temp.FullName, "database", "migrations"));
            File.WriteAllText(Path.Combine(migrations.FullName, "test_failure.sql"),
                "CREATE TABLE rollback_probe(id INTEGER); INSERT INTO missing_test_table VALUES(1);");
            Environment.CurrentDirectory = temp.FullName;
            Assert.Throws<SqliteException>(() => new DatabaseMigrationRunner(db).Run());
            Assert.Equal(0L, db.ExecuteScalar("SELECT COUNT(*) FROM sqlite_master WHERE name='rollback_probe'"));
            Assert.Equal(0L, db.ExecuteScalar("SELECT COUNT(*) FROM SchemaMigrations WHERE script_name='test_failure.sql'"));
        }
        finally
        {
            Environment.CurrentDirectory = previous;
            temp.Delete(true);
        }
    }
}
