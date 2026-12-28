using FocusUp.Application.Strategies;
using FocusUp.Domain.Enums;
using Status = FocusUp.Domain.Enums.TaskStatus;

namespace FocusUp.Tests.Strategies;

public class CriticalBadgeEligibilityTests
{
    private static Badge BadgeFor(BadgeRuleType type, int threshold) =>
        new("Fixture badge", "Eligibility test", type, threshold, BadgeRarity.Common, "#abcdef", "#123456");

    [Fact]
    public void DeadlineBadgeRejectsIncompleteAndOverdueTasksAndRequiresARealDeadline()
    {
        var deadline = new DateTime(2026, 12, 28, 16, 0, 0);
        var open = new Task(1, "Pending", "", TaskDifficultyType.Easy, 30, Status.Open, dueDate: deadline);
        var noDeadline = new Task(1, "No deadline", "", TaskDifficultyType.Easy, 30, Status.Completed);
        noDeadline.SetCompletedAt(deadline);
        var late = new Task(1, "Late task", "", TaskDifficultyType.Easy, 30, Status.Completed, dueDate: deadline);
        late.SetCompletedAt(deadline.AddMinutes(1));
        var early = new Task(1, "Early task", "", TaskDifficultyType.Easy, 30, Status.Completed, dueDate: deadline);
        early.SetCompletedAt(deadline.AddMinutes(-6));
        var eligible = new Task(1, "On time", "", TaskDifficultyType.Easy, 30, Status.Completed, dueDate: deadline);
        eligible.SetCompletedAt(deadline.AddMinutes(-5));

        var badge = BadgeFor(BadgeRuleType.consistency_check_deadline, 5);
        var rule = new ConsistencyDeadlineBadgeRule();
        Assert.False(rule.IsUnlocked(new BadgeContext(new UserStats(1), [open, noDeadline, late, early]), badge));
        Assert.True(rule.IsUnlocked(new BadgeContext(new UserStats(1), [open, noDeadline, late, early, eligible]), badge));
    }

    [Fact]
    public void EveningBadgeIgnoresIncompleteTasksAndRequiresThresholdTime()
    {
        var date = new DateTime(2026, 12, 28);
        var open = new Task(1, "Open", "", TaskDifficultyType.Easy, 30, Status.Open);
        var early = new Task(1, "Early", "", TaskDifficultyType.Easy, 30, Status.Completed);
        early.SetCompletedAt(date.AddHours(18).AddMinutes(-1));
        var onTime = new Task(1, "Eligible", "", TaskDifficultyType.Easy, 30, Status.Completed);
        onTime.SetCompletedAt(date.AddHours(18));
        var badge = BadgeFor(BadgeRuleType.consistency_check_evening, 18);
        var rule = new ConsistencyEveningBadgeRule();
        Assert.False(rule.IsUnlocked(new BadgeContext(new UserStats(1), [open, early]), badge));
        Assert.True(rule.IsUnlocked(new BadgeContext(new UserStats(1), [open, early, onTime]), badge));
    }

    [Fact]
    public void FirstEverActivityDoesNotEarnARecoveryBadge()
    {
        var badge = BadgeFor(BadgeRuleType.comeback_after_break, 5);
        var rule = new ComebackAfterBreakBadgeRule();
        Assert.False(rule.IsUnlocked(new BadgeContext(new UserStats(1), []), badge));
    }
}
