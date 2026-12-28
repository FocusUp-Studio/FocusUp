using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AsyncTask = System.Threading.Tasks.Task;

namespace FocusUp.Tests.Http;

public class ReportingTests
{
    private static readonly int[] ExpectedCompletedTasks = [0, 2, 0];
    private static readonly int[] ExpectedXpGained = [0, 30, 0];
    internal static async System.Threading.Tasks.Task<int> CreateTask(HttpClient client, string title)
    {
        var result = await client.PostAsJsonAsync("/api/tasks", new { title, difficulty = "Easy", durationMin = 30 });
        result.EnsureSuccessStatusCode();
        return await result.Content.ReadFromJsonAsync<int>();
    }

    [Theory]
    [InlineData(7)]
    [InlineData(14)]
    [InlineData(91)]
    [InlineData(null)]
    public async AsyncTask RequestedPeriodIncludesTodayAndHasExactlyRequestedDays(int? days)
    {
        using var host = new ApiHost();
        using var user = await host.User("anna");
        var data = await user.GetFromJsonAsync<JsonElement[]>("/api/stats/productivity" +
            (days.HasValue ? $"?rangeInDays={days}" : ""));
        Assert.Equal(days ?? 7, data!.Length);
        Assert.Equal(DateTime.Today, data.Last().GetProperty("date").GetDateTime().Date);
        Assert.All(data, row => Assert.Equal(0, row.GetProperty("xpGained").GetInt32()));
    }

    [Fact]
    public async AsyncTask ExplicitIntervalAggregatesOnlyOwnDataAndFillsEmptyDays()
    {
        using var host = new ApiHost();
        using var user = await host.User("anna");
        using var other = await host.User("bert");
        foreach (var client in new[] { user, user, other })
        {
            var id = await CreateTask(client, "Task");
            (await client.PostAsync($"/api/tasks/{id}/complete", null)).EnsureSuccessStatusCode();
        }
        host.Db.GetConnection();
        host.Db.ExecuteNonQuery("UPDATE Task SET completed_at='2026-03-02 12:00:00'; UPDATE XPEvent SET created_at='2026-03-02 12:00:00', amount=15;");
        const string period = "?from=2026-03-01&to=2026-03-03";
        var summary = await user.GetFromJsonAsync<JsonElement>("/api/stats" + period);
        Assert.Equal(2, summary.GetProperty("tasksDone").GetInt32());
        Assert.Equal(30, summary.GetProperty("totalXp").GetInt32());
        Assert.Equal(60, summary.GetProperty("totalTimeMin").GetInt32());
        var data = await user.GetFromJsonAsync<JsonElement[]>("/api/stats/productivity" + period);
        Assert.Equal(ExpectedCompletedTasks, data!.Select(row => row.GetProperty("completedTasks").GetInt32()));
        Assert.Equal(ExpectedXpGained, data!.Select(row => row.GetProperty("xpGained").GetInt32()));
    }

    [Theory]
    [InlineData("?from=2026-01-01")]
    [InlineData("?from=2026-01-02&to=2026-01-01")]
    [InlineData("?rangeInDays=-1")]
    public async AsyncTask InvalidPeriodReturnsBadRequest(string query)
    {
        using var host = new ApiHost();
        using var user = await host.User("anna");
        Assert.Equal(HttpStatusCode.BadRequest, (await user.GetAsync("/api/stats" + query)).StatusCode);
    }

    [Fact]
    public async AsyncTask CompletionUpdatesDashboardAndCannotRewardTwice()
    {
        using var host = new ApiHost();
        using var user = await host.User("anna");
        var first = await CreateTask(user, "First");
        var second = await CreateTask(user, "Second");
        foreach (int id in new[] { first, second })
            (await user.PostAsync($"/api/tasks/{id}/complete", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Conflict, (await user.PostAsync($"/api/tasks/{second}/complete", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await user.DeleteAsync($"/api/tasks/{second}")).StatusCode);
        host.Db.GetConnection();
        host.Db.ExecuteNonQuery("UPDATE TaskLog SET created_at='2020-01-01' WHERE task_id=@id", "@id", first);
        var dashboard = await user.GetFromJsonAsync<JsonElement>("/api/dashboard?taskLogLimit=1");
        Assert.Equal(second, Assert.Single(dashboard.GetProperty("lastCompletedTasks").EnumerateArray()).GetProperty("taskId").GetInt32());
        Assert.Equal(2, dashboard.GetProperty("tasksDone").GetInt32());
        Assert.Equal(0, dashboard.GetProperty("tasksOpen").GetInt32());
        Assert.Equal(60, dashboard.GetProperty("totalTimeMin").GetInt32());
        Assert.Equal(42, dashboard.GetProperty("totalXp").GetInt32());
        Assert.Equal(1, dashboard.GetProperty("level").GetInt32());
        Assert.Equal(.42, dashboard.GetProperty("progressToNextLevel").GetDouble(), 6);
    }
}
