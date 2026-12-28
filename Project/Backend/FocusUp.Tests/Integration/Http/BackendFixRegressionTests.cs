using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FocusUp.Application.Services;
using FocusUp.Application.Strategies;
using FocusUp.Domain.Enums;
using FocusUp.Infrastructure.Repositories;
using AsyncTask = System.Threading.Tasks.Task;

namespace FocusUp.Tests.Http;

public class BackendFixRegressionTests
{
    [Theory]
    [InlineData(false, true)]
    [InlineData(false, false)]
    [InlineData(true, true)]
    [InlineData(true, false)]
    public async AsyncTask InvalidCategoryDoesNotModifyTaskOrCounters(bool update, bool foreign)
    {
        using var host = new ApiHost();
        using var owner = await host.User("owner");
        using var other = await host.User("other");
        var category = await owner.PostAsJsonAsync("/api/categories", new { name = "Private", color = "#123456" });
        category.EnsureSuccessStatusCode();
        int categoryId = foreign ? await category.Content.ReadFromJsonAsync<int>() : -1;
        int taskId = update ? await ReportingTests.CreateTask(other, "Original") : 0;
        var body = new { title = "Changed", difficulty = "Easy", durationMin = 30, categoryId, status = "Open" };
        var result = update
            ? await other.PutAsJsonAsync($"/api/tasks/{taskId}", body)
            : await other.PostAsJsonAsync("/api/tasks", body);
        Assert.Equal(foreign ? HttpStatusCode.Forbidden : HttpStatusCode.BadRequest, result.StatusCode);
        var dashboard = await other.GetFromJsonAsync<JsonElement>("/api/dashboard");
        Assert.Equal(update ? 1 : 0, dashboard.GetProperty("tasksOpen").GetInt32());
        var tasks = await other.GetFromJsonAsync<JsonElement[]>("/api/tasks");
        if (update) Assert.Equal("Original", Assert.Single(tasks!).GetProperty("title").GetString());
        else Assert.Empty(tasks!);
    }

    [Theory]
    [InlineData("/api/stats?rangeInDays=0")]
    [InlineData("/api/stats/productivity?rangeInDays=0")]
    [InlineData("/api/stats/productivity?rangeInDays=-1")]
    [InlineData("/api/stats/productivity?from=2026-01-02&to=2026-01-01")]
    public async AsyncTask InvalidPeriodsAreRejectedOnBothEndpoints(string url)
    {
        using var host = new ApiHost();
        using var user = await host.User("user");
        Assert.Equal(HttpStatusCode.BadRequest, (await user.GetAsync(url)).StatusCode);
    }

    [Fact]
    public async AsyncTask AnonymousAccountDeletionReturnsUnauthorized()
    {
        using var host = new ApiHost();
        using var client = host.Client();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.DeleteAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public void BadgeUpdatePreservesTextRarity()
    {
        var repository = new BadgeRepository(TestDatabaseHelper.Db);
        var badge = new Badge("Rare", "Round trip", BadgeRuleType.streak, 3, BadgeRarity.Rare, "#123456", "#FFFFFF");
        int id = repository.Insert(badge);
        badge.SetId(id);
        badge.Rename("Updated");
        repository.Update(badge);
        var loaded = repository.GetById(id)!;
        Assert.Equal("Updated", loaded.Name);
        Assert.Equal(BadgeRarity.Rare, loaded.Rarity);
    }

    [Theory]
    [InlineData(6, false)]
    [InlineData(7, true)]
    [InlineData(8, true)]
    public async AsyncTask ComebackUnlocksDuringCompletionUsingPreviousActivity(int gap, bool expected)
    {
        using var host = new ApiHost();
        using var client = await host.User("user");
        int badge = TestDatabaseHelper.InsertBadge(new Badge("Comeback", "Return after 7 days",
            BadgeRuleType.comeback_after_break, 7, BadgeRarity.Rare, "#123456", "#FFFFFF"));
        int id = await ReportingTests.CreateTask(client, "Come back");
        host.Db.GetConnection();
        host.Db.ExecuteNonQuery("UPDATE UserStats SET last_active_at=@date", "@date", DateTime.Today.AddDays(-gap));
        (await client.PostAsync($"/api/tasks/{id}/complete", null)).EnsureSuccessStatusCode();
        var badges = await client.GetFromJsonAsync<JsonElement[]>("/api/badges/unlocked");
        Assert.Equal(expected, badges!.Any(b => b.GetProperty("id").GetInt32() == badge));
        host.Db.GetConnection();
        var date = host.Db.ExecuteScalar("SELECT last_active_at FROM UserStats");
        Assert.Equal(DateTime.Today, DateTime.Parse(Convert.ToString(date)!).Date);
    }

    [Theory]
    [InlineData("2025-12-31", "2026-01-07", true)]
    [InlineData("2026-02-27", "2026-03-06", true)]
    [InlineData("2026-01-31", "2026-02-06", false)]
    public void ComebackUsesElapsedCalendarDays(string lastActivity, string today, bool expected)
    {
        var stats = new UserStats(1) { LastActiveAt = DateTime.Parse(lastActivity) };
        var rule = new ComebackAfterBreakBadgeRule(new FixedTimeProvider(DateTimeOffset.Parse(today + "T12:00:00Z")));
        var badge = new Badge("Comeback", "", BadgeRuleType.comeback_after_break, 7, BadgeRarity.Common, "#FFFFFF", "#000000");
        Assert.Equal(expected, rule.IsUnlocked(new BadgeContext(stats, []), badge));
    }

    private sealed class FixedTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
        public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    }
}
