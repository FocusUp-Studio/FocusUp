using System.Net;
using AsyncTask = System.Threading.Tasks.Task;

namespace FocusUp.Tests.Http;

public class TaskCompletionConcurrencyTests
{
    [Theory]
    [InlineData(2)]
    [InlineData(8)]
    public async AsyncTask ConcurrentDuplicateCompletionsRewardOnce(int requestCount)
    {
        using var host = new ApiHost();
        using var user = await host.User("anna");
        host.Db.ExecuteNonQuery("INSERT INTO Badge(name,rule_type,rule_value) VALUES ('First','tasks_completed',1)");
        int id = await ReportingTests.CreateTask(user, "Parallel");
        var pending = Enumerable.Range(0, requestCount).Select(_ => user.PostAsync($"/api/tasks/{id}/complete", null)).ToArray();
        var responses = await AsyncTask.WhenAll(pending).WaitAsync(TimeSpan.FromSeconds(15));
        await AssertCompletionStatuses(responses,
            new[] { HttpStatusCode.OK }.Concat(Enumerable.Repeat(HttpStatusCode.Conflict, requestCount - 1)));
        host.Db.GetConnection();
        Assert.Equal(1L, host.Db.ExecuteScalar("SELECT COUNT(*) FROM XPEvent"));
        Assert.Equal(1L, host.Db.ExecuteScalar("SELECT COUNT(*) FROM TaskLog"));
        Assert.Equal(1L, host.Db.ExecuteScalar("SELECT COUNT(*) FROM UserBadge"));
        Assert.Equal(21L, host.Db.ExecuteScalar("SELECT total_xp FROM UserStats"));
        Assert.Equal(1L, host.Db.ExecuteScalar("SELECT tasks_done FROM UserStats"));
        Assert.Equal(30L, host.Db.ExecuteScalar("SELECT total_time_min FROM UserStats"));
        Assert.Equal(1L, host.Db.ExecuteScalar("SELECT streak_count FROM UserStats"));

        // The failed duplicate requests must leave the database usable.
        int nextId = await ReportingTests.CreateTask(user, "Next");
        (await user.PostAsync($"/api/tasks/{nextId}/complete", null)).EnsureSuccessStatusCode();
        Assert.Equal(42L, host.Db.ExecuteScalar("SELECT total_xp FROM UserStats"));
    }

    [Fact]
    public async AsyncTask ConcurrentDifferentTasksPreserveAllRewards()
    {
        using var host = new ApiHost();
        using var user = await host.User("anna");
        host.Db.ExecuteNonQuery("INSERT INTO Badge(name,rule_type,rule_value) VALUES ('First','tasks_completed',1)");
        var ids = new List<int>();
        for (int i = 0; i < 4; i++)
            ids.Add(await ReportingTests.CreateTask(user, $"Parallel {i}"));

        var responses = await AsyncTask.WhenAll(ids.Select(id => user.PostAsync($"/api/tasks/{id}/complete", null)))
            .WaitAsync(TimeSpan.FromSeconds(15));
        await AssertCompletionStatuses(responses, Enumerable.Repeat(HttpStatusCode.OK, ids.Count));

        Assert.Equal(4L, host.Db.ExecuteScalar("SELECT COUNT(*) FROM XPEvent"));
        Assert.Equal(4L, host.Db.ExecuteScalar("SELECT COUNT(*) FROM TaskLog"));
        Assert.Equal(4L, host.Db.ExecuteScalar("SELECT COUNT(*) FROM Task WHERE status='Completed'"));
        Assert.Equal(84L, host.Db.ExecuteScalar("SELECT total_xp FROM UserStats"));
        Assert.Equal(4L, host.Db.ExecuteScalar("SELECT tasks_done FROM UserStats"));
        Assert.Equal(0L, host.Db.ExecuteScalar("SELECT tasks_open FROM UserStats"));
        Assert.Equal(120L, host.Db.ExecuteScalar("SELECT total_time_min FROM UserStats"));
        Assert.Equal(1L, host.Db.ExecuteScalar("SELECT streak_count FROM UserStats"));
        Assert.Equal(1L, host.Db.ExecuteScalar("SELECT COUNT(*) FROM UserBadge"));
    }

    [Fact]
    public async AsyncTask BadgeFailureRollsBackCompletionAndAllowsRetry()
    {
        using var host = new ApiHost();
        using var user = await host.User("anna");
        int id = await ReportingTests.CreateTask(user, "Rollback badge");
        host.Db.ExecuteNonQuery("INSERT INTO Badge(name,rule_type,rule_value) VALUES ('First','tasks_completed',1)");
        host.Db.ExecuteNonQuery("CREATE TRIGGER fail_badge BEFORE INSERT ON UserBadge BEGIN SELECT RAISE(ABORT, 'test'); END");
        try
        {
            Assert.Equal(HttpStatusCode.InternalServerError, (await user.PostAsync($"/api/tasks/{id}/complete", null)).StatusCode);
            Assert.Equal("Open", host.Db.ExecuteScalar("SELECT status FROM Task WHERE id=@id", "@id", id));
            Assert.Equal(0L, host.Db.ExecuteScalar("SELECT total_xp + tasks_done + total_time_min + streak_count FROM UserStats"));
            foreach (var table in new[] { "XPEvent", "TaskLog", "UserBadge" })
                Assert.Equal(0L, host.Db.ExecuteScalar("SELECT COUNT(*) FROM " + table));
        }
        finally { host.Db.ExecuteNonQuery("DROP TRIGGER fail_badge"); }

        (await user.PostAsync($"/api/tasks/{id}/complete", null)).EnsureSuccessStatusCode();
        Assert.Equal(21L, host.Db.ExecuteScalar("SELECT total_xp FROM UserStats"));
        Assert.Equal(1L, host.Db.ExecuteScalar("SELECT COUNT(*) FROM UserBadge"));
    }

    private static async AsyncTask AssertCompletionStatuses(HttpResponseMessage[] responses, IEnumerable<HttpStatusCode> expected)
    {
        var details = await AsyncTask.WhenAll(responses.Select(async response =>
            $"{(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}"));
        try
        {
            Assert.True(expected.Order().SequenceEqual(responses.Select(response => response.StatusCode).Order()),
                string.Join(Environment.NewLine, details));
        }
        finally
        {
            foreach (var response in responses)
                response.Dispose();
        }
    }

}
