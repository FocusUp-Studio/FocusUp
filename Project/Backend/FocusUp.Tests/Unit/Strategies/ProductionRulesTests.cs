using FocusUp.Application.Services;
using FocusUp.Application.Strategies;
using FocusUp.Application.Strategies.Interfaces;
using FocusUp.Domain.Enums;
using Status = FocusUp.Domain.Enums.TaskStatus;

namespace FocusUp.Tests.Strategies;

public class ProductionRulesTests
{
    [Theory]
    [InlineData(TaskDifficultyType.Easy, 2, 0, 10)]
    [InlineData(TaskDifficultyType.Easy, 3, 0, 11)]
    [InlineData(TaskDifficultyType.Medium, 30, 0, 31)]
    [InlineData(TaskDifficultyType.Hard, 30, 5, 46)]
    public void XpUsesDifficultyWholeMinutesAndStreak(TaskDifficultyType difficulty, int minutes, int streak, int expected)
    {
        var task = new Task(1, "Test", "", difficulty, minutes, Status.Open);
        Assert.Equal(expected, new DefaultXpCalculationStrategy().CalculateXP(task, streak));
    }

    [Theory]
    [InlineData(99, 1, .99)]
    [InlineData(100, 2, 0)]
    [InlineData(101, 2, 1.0 / 300)]
    [InlineData(399, 2, 299.0 / 300)]
    [InlineData(400, 3, 0)]
    public void LevelAndProgressAtThresholds(int xp, int level, double progress)
    {
        var rule = new QuadraticLevelStrategy();
        Assert.Equal(level, rule.CalculateLevel(xp));
        Assert.Equal(progress, rule.CalculateProgressToNextLevel(xp), 8);
    }

    [Theory]
    [InlineData(0, 3)]
    [InlineData(1, 4)]
    [InlineData(2, 1)]
    public void StreakCountsCalendarDaysAcrossNewYear(int days, int expected)
    {
        var last = new DateTime(2025, 12, 31, 23, 59, 0);
        var stats = new UserStats(1, 0, 0, 0, 0, 3, 3, last);
        var service = new StreakService(null!, new DefaultStreakRuleStrategy());
        Assert.Equal(expected, service.CalculateNewStreak(stats, last.AddDays(days)));
    }

    public static TheoryData<BadgeRuleType, int> BadgeCases()
    {
        var cases = new TheoryData<BadgeRuleType, int>();
        foreach (var type in Enum.GetValues<BadgeRuleType>())
            for (int offset = -1; offset <= 1; offset++)
                cases.Add(type, offset);
        return cases;
    }

    [Theory, MemberData(nameof(BadgeCases))]
    public void BadgeUnlocksAtItsThreshold(BadgeRuleType type, int offset)
    {
        const int threshold = 3;
        int actual = threshold + offset;
        var today = DateTime.Today;
        var stats = new UserStats(1, actual, actual, 0, actual, actual, actual,
            lastActiveAt: today.AddDays(-actual));
        var tasks = new List<Task>();
        for (int i = 0; i < actual; i++)
        {
            var difficulty = type == BadgeRuleType.difficulty_achived_easy ? TaskDifficultyType.Easy : TaskDifficultyType.Hard;
            var completed = today.AddHours(actual);
            var task = new Task(1, "Completed", "", difficulty, actual, Status.Completed, dueDate: completed.AddMinutes(actual));
            task.SetCompletedAt(completed);
            tasks.Add(task);
        }
        IBadgeRule rule = type switch
        {
            BadgeRuleType.tasks_completed => new TasksCompletedBadgeRule(),
            BadgeRuleType.xp_total => new TotalXpBadgeRule(),
            BadgeRuleType.streak => new StreakBadgeRule(),
            BadgeRuleType.time_logged => new TimeLoggedBadgeRule(),
            BadgeRuleType.difficulty_achived_easy => new DifficultyEasyBadgeRule(),
            BadgeRuleType.difficulty_achived_hard => new DifficultyHardBadgeRule(),
            BadgeRuleType.difficulty_achived_hardcore => new DifficultyHardcoreBadgeRule(),
            BadgeRuleType.consistency_check_morning => new ConsistencyMorningBadgeRule(),
            BadgeRuleType.consistency_check_evening => new ConsistencyEveningBadgeRule(),
            BadgeRuleType.consistency_check_deadline => new ConsistencyDeadlineBadgeRule(),
            BadgeRuleType.comeback_after_break => new ComebackAfterBreakBadgeRule(),
            BadgeRuleType.tasks_completed_single_day => new TasksCompletedSingleDayBadgeRule(),
            BadgeRuleType.long_task_duration => new LongTaskDurationBadgeRule(),
            _ => throw new ArgumentOutOfRangeException(nameof(type))
        };
        var badge = new Badge("Badge", "", type, threshold, BadgeRarity.Common, "#FFFFFF", "#000000");
        bool expected = type is BadgeRuleType.consistency_check_morning or BadgeRuleType.consistency_check_deadline
            ? actual <= threshold : actual >= threshold;
        Assert.Equal(type, rule.GetRuleType());
        Assert.Equal(expected, rule.IsUnlocked(new BadgeContext(stats, tasks), badge));
    }
}
