using FocusUp.Application.Services;
using FocusUp.Common.Exceptions;
using FocusUp.Domain.Enums;
using FocusUp.Infrastructure.Repositories;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AsyncTask = System.Threading.Tasks.Task;

namespace FocusUp.Tests.Http;

public class ConsistencyTests
{
    [Theory]
    [InlineData("none", true)]
    [InlineData("log", false)]
    [InlineData("xp", false)]
    [InlineData("completed", false)]
    public async AsyncTask CompletionEligibilityChecksRecordedHistory(string history, bool expected)
    {
        using var host = new ApiHost();
        using var user = await host.User("anna");
        int id = await ReportingTests.CreateTask(user, "Task");
        int owner = (await user.GetFromJsonAsync<JsonElement>("/api/auth/me")).GetProperty("id").GetInt32();
        using var scope = host.Services.CreateScope();
        var service = scope.ServiceProvider.GetRequiredService<TaskCompletionService>();
        if (history == "log")
            scope.ServiceProvider.GetRequiredService<TaskLogRepository>().Insert(new TaskLog(owner, id, RewardReason.TaskCompleted, 10));
        if (history == "xp")
            scope.ServiceProvider.GetRequiredService<XPEventRepository>().Insert(new XpEvent(owner, 10, RewardReason.TaskCompleted, id));
        if (history == "completed")
            (await user.PostAsync($"/api/tasks/{id}/complete", null)).EnsureSuccessStatusCode();
        Assert.Equal(expected, service.CanCompleteTask(id, owner));
        Assert.Equal(history == "completed", service.IsAlreadyCompleted(id));
        Assert.False(service.CanCompleteTask(id, owner + 1));
        Assert.False(service.CanCompleteTask(-1, owner));
        Assert.False(service.IsAlreadyCompleted(-1));
        Assert.Throws<TaskNotFoundException>(() => service.CompleteTask(-1, owner));
        Assert.Throws<UserStatsNotFoundException>(() => service.CompleteTask(id, -1));
    }

    [Fact]
    public async AsyncTask LateDatabaseFailureRollsBackAllRewards()
    {
        using var host = new ApiHost();
        using var user = await host.User("anna");
        int id = await ReportingTests.CreateTask(user, "Rollback");
        host.Db.GetConnection();
        host.Db.ExecuteNonQuery("CREATE TRIGGER fail_stats BEFORE UPDATE ON UserStats BEGIN SELECT RAISE(ABORT, 'test'); END");
        try
        {
            Assert.Equal(HttpStatusCode.InternalServerError, (await user.PostAsync($"/api/tasks/{id}/complete", null)).StatusCode);
            host.Db.GetConnection();
            Assert.Equal("Open", host.Db.ExecuteScalar("SELECT status FROM Task WHERE id=@id", "@id", id));
            Assert.Equal(0L, host.Db.ExecuteScalar("SELECT total_xp + tasks_done + total_time_min + streak_count FROM UserStats"));
            foreach (var table in new[] { "XPEvent", "TaskLog", "UserBadge" })
                Assert.Equal(0L, host.Db.ExecuteScalar("SELECT COUNT(*) FROM " + table));
        }
        finally { host.Db.GetConnection(); host.Db.ExecuteNonQuery("DROP TRIGGER fail_stats"); }
    }

    [Fact]
    public async AsyncTask ConcurrentCompletionsRewardOnce()
    {
        using var host = new ApiHost();
        using var user = await host.User("anna");
        int id = await ReportingTests.CreateTask(user, "Parallel");
        var pending = Enumerable.Range(0, 2).Select(_ => user.PostAsync($"/api/tasks/{id}/complete", null)).ToArray();
        var responses = await AsyncTask.WhenAll(pending).WaitAsync(TimeSpan.FromSeconds(15));
        Assert.Equal(new[] { HttpStatusCode.OK, HttpStatusCode.Conflict }, responses.Select(r => r.StatusCode).Order());
        host.Db.GetConnection();
        Assert.Equal(1L, host.Db.ExecuteScalar("SELECT COUNT(*) FROM XPEvent"));
        Assert.Equal(1L, host.Db.ExecuteScalar("SELECT COUNT(*) FROM TaskLog"));
        Assert.Equal(21L, host.Db.ExecuteScalar("SELECT total_xp FROM UserStats"));
    }

    [Fact]
    public async AsyncTask TwoBadgesUnlockOnlyForCompletingUser()
    {
        using var host = new ApiHost();
        using var owner = await host.User("anna");
        using var other = await host.User("bob");
        host.Db.GetConnection();
        host.Db.ExecuteNonQuery("""
            INSERT INTO Badge(name,rule_type,rule_value) VALUES ('First','tasks_completed',1), ('Starter','xp_total',1);
            """);
        int id = await ReportingTests.CreateTask(owner, "Earn");
        (await owner.PostAsync($"/api/tasks/{id}/complete", null)).EnsureSuccessStatusCode();
        Assert.Equal(2, (await owner.GetFromJsonAsync<JsonElement[]>("/api/badges/unlocked"))!.Length);
        Assert.Empty((await other.GetFromJsonAsync<JsonElement[]>("/api/badges/unlocked"))!);
        Assert.Equal(2, (await other.GetFromJsonAsync<JsonElement[]>("/api/badges/locked"))!.Length);
        Assert.Empty((await owner.GetFromJsonAsync<JsonElement[]>("/api/badges/locked"))!);
    }

    [Fact]
    public async AsyncTask CannotAssignAnotherUsersCategory()
    {
        using var host = new ApiHost();
        using var owner = await host.User("anna");
        using var other = await host.User("bob");
        var category = await owner.PostAsJsonAsync("/api/categories", new { name = "Privat", color = "#334455" });
        category.EnsureSuccessStatusCode();
        int categoryId = await category.Content.ReadFromJsonAsync<int>();
        var result = await other.PostAsJsonAsync("/api/tasks", new { title = "Task", difficulty = "Easy", durationMin = 5, categoryId });
        Assert.Contains(result.StatusCode, new[] { HttpStatusCode.Forbidden, HttpStatusCode.BadRequest, HttpStatusCode.NotFound });
        host.Db.GetConnection();
        Assert.Equal(0L, host.Db.ExecuteScalar("SELECT COUNT(*) FROM Task"));
    }
}
