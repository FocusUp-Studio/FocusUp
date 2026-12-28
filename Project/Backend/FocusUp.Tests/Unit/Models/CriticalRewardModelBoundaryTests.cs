using FocusUp.Domain.Enums;

namespace FocusUp.Tests.Models;

public class CriticalRewardModelBoundaryTests
{
    [Theory]
    [InlineData(-1, 0, 0, 0, 0, 0, 0)]
    [InlineData(1, -1, 0, 0, 0, 0, 0)]
    [InlineData(1, 0, -1, 0, 0, 0, 0)]
    [InlineData(1, 0, 0, -1, 0, 0, 0)]
    [InlineData(1, 0, 0, 0, -1, 0, 0)]
    [InlineData(1, 0, 0, 0, 0, -1, 0)]
    [InlineData(1, 0, 0, 0, 0, 0, -1)]
    public void RejectsEachNegativeUserStatisticsValue(int userId, int xp, int done, int open, int duration, int streak, int best)
    {
        var stats = new UserStats(userId, xp, done, open, duration, streak, best);
        Assert.False(stats.ValidateData());
        Assert.True(new UserStats(1, 0, 0, 0, 0, 0, 0).ValidateData());
    }

    [Fact]
    public void CompletionUpdatesCountersWithoutCreatingNegativeOpenCounts()
    {
        var today = new DateTime(2026, 12, 28);
        var stats = new UserStats(1, 100, 1, 1, 30, 1, 2);
        stats.ApplyTaskCompletion(15, today);
        Assert.Equal(2, stats.TasksDone);
        Assert.Equal(0, stats.TasksOpen);
        Assert.Equal(45, stats.TotalTimeMin);
        Assert.Equal(today, stats.LastActiveAt);
        stats.DecrementTasksOpen();
        Assert.Equal(0, stats.TasksOpen);
        stats.AddXp(10);
        Assert.Equal(110, stats.TotalXp);
        stats.RemoveTaskCompletion(15, today);
        Assert.Equal(1, stats.TasksDone);
        Assert.Equal(1, stats.TasksOpen);
        Assert.Equal(30, stats.TotalTimeMin);
        Assert.True(stats.ValidateData());
    }

    [Theory]
    [InlineData("", "Valid description", 1, "#abcdef", "#123456")]
    [InlineData("Valid name", " ", 1, "#abcdef", "#123456")]
    [InlineData("Valid name", "Valid description", -1, "#abcdef", "#123456")]
    [InlineData("Valid name", "Valid description", 1, "", "#123456")]
    [InlineData("Valid name", "Valid description", 1, "#abcdef", "")]
    public void BadgeCannotBeAwardedFromInvalidMetadata(string name, string description, int value, string primary, string secondary)
    {
        var badge = new Badge(name, description, BadgeRuleType.tasks_completed, value, BadgeRarity.Common, primary, secondary);
        Assert.False(badge.ValidateData());
        Assert.True(new Badge("Name", "Description", BadgeRuleType.tasks_completed, 1, BadgeRarity.Common, "#abcdef", "#123456").ValidateData());
    }
}
