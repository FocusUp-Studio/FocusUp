using System.Net;
using System.Net.Http.Json;
using AsyncTask = System.Threading.Tasks.Task;

namespace FocusUp.Tests.Http;

public class CriticalPersistenceFailureTests
{
    private const string InternalFailure = "private-db-fixture-detail";

    private static async AsyncTask AssertSanitizedFailure(HttpResponseMessage response)
    {
        Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("An unexpected error has occurred.", body);
        Assert.DoesNotContain(InternalFailure, body);
        Assert.DoesNotContain("SqliteException", body);
    }

    [Fact]
    public async AsyncTask RegistrationCannotLeaveAnAccountWithoutStatisticsWhenInsertFails()
    {
        using var host = new ApiHost("Production");
        using var client = host.Client();
        host.Db.ExecuteNonQuery("""
            CREATE TRIGGER reject_fixture_stats BEFORE INSERT ON UserStats
            BEGIN SELECT RAISE(ABORT, 'private-db-fixture-detail'); END
            """);
        try
        {
            await AssertSanitizedFailure(await client.PostAsJsonAsync("/api/auth/register",
                new { username = "rollback-user", email = "rollback-user@example.test", password = "FixturePassword42!" }));
            Assert.Equal(0L, host.Db.ExecuteScalar("SELECT COUNT(*) FROM User WHERE username = 'rollback-user'"));
        }
        finally
        {
            host.Db.ExecuteNonQuery("DROP TRIGGER reject_fixture_stats");
        }
        var successful = await client.PostAsJsonAsync("/api/auth/register",
            new { username = "rollback-user", email = "rollback-user@example.test", password = "FixturePassword42!" });
        Assert.Equal(HttpStatusCode.Created, successful.StatusCode);
        Assert.Equal(1L, host.Db.ExecuteScalar("""
            SELECT COUNT(*) FROM User INNER JOIN UserStats ON UserStats.user_id = User.id
            WHERE User.username = 'rollback-user'
            """));
    }

    [Fact]
    public async AsyncTask CategoryWritesReturnGenericErrorsAndKeepOriginalDataOnConstraintFailure()
    {
        using var host = new ApiHost("Production");
        using var client = await host.User("category-failure");
        var before = await client.PostAsJsonAsync("/api/categories", new { name = "Existing", color = "#123456" });
        Assert.Equal(HttpStatusCode.Created, before.StatusCode);
        int id = await before.Content.ReadFromJsonAsync<int>();
        host.Db.ExecuteNonQuery("""
            CREATE TRIGGER reject_category_insert BEFORE INSERT ON Category
            BEGIN SELECT RAISE(ABORT, 'private-db-fixture-detail'); END;
            CREATE TRIGGER reject_category_update BEFORE UPDATE ON Category
            BEGIN SELECT RAISE(ABORT, 'private-db-fixture-detail'); END;
            CREATE TRIGGER reject_category_delete BEFORE DELETE ON Category
            BEGIN SELECT RAISE(ABORT, 'private-db-fixture-detail'); END;
            """);
        try
        {
            await AssertSanitizedFailure(await client.PostAsJsonAsync("/api/categories", new { name = "Another", color = "#000000" }));
            await AssertSanitizedFailure(await client.PutAsJsonAsync($"/api/categories/{id}", new { name = "Changed", color = "#000000" }));
            await AssertSanitizedFailure(await client.DeleteAsync($"/api/categories/{id}"));
            Assert.Equal(1L, host.Db.ExecuteScalar("SELECT COUNT(*) FROM Category"));
            Assert.Equal("Existing", host.Db.ExecuteScalar("SELECT name FROM Category"));
        }
        finally
        {
            host.Db.ExecuteNonQuery("""
                DROP TRIGGER reject_category_insert;
                DROP TRIGGER reject_category_update;
                DROP TRIGGER reject_category_delete;
                """);
        }
        Assert.Equal(HttpStatusCode.OK, (await client.DeleteAsync($"/api/categories/{id}")).StatusCode);
    }
}
