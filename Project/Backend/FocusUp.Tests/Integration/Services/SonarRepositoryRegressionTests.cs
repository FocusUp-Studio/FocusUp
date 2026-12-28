using FocusUp.Application.Services;
using FocusUp.Application.Strategies;
using FocusUp.Domain.Enums;
using FocusUp.Infrastructure.Repositories;

namespace FocusUp.Tests.Integration.Services;

public class SonarRepositoryRegressionTests
{
    [Fact]
    public void TotalXpForEmptyHistoryReturnsZeroAndExcludesOtherUsers()
    {
        var db = TestDatabaseHelper.Db;
        int user = TestDatabaseHelper.InsertUser();
        int other = TestDatabaseHelper.InsertUser();
        var repo = new XPEventRepository(db);
        repo.Insert(new XpEvent(other, 25, RewardReason.ManualAdjustment));

        Assert.Equal(0, repo.GetTotalXpByUserId(user));
        Assert.Equal(0, repo.GetTotalXpByUserId(user, DateTime.Today.AddDays(-1), DateTime.Today.AddDays(1)));
        Assert.Equal(25, repo.GetTotalXpByUserId(other));
        repo.Insert(new XpEvent(user, 7, RewardReason.ManualAdjustment));
        Assert.Equal(7, repo.GetTotalXpByUserId(user));
    }

    [Fact]
    public void BaseRepositoryDeletesOnlyTheChosenTableRow()
    {
        var db = TestDatabaseHelper.Db;
        int user = TestDatabaseHelper.InsertUser();
        int other = TestDatabaseHelper.InsertUser();
        var users = new UserRepository(db);
        var tasks = new TaskRepository(db);
        int taskId = tasks.Insert(new Task(user, "x' OR 1=1 --", "literal contents", TaskDifficultyType.Easy, 10, FocusUp.Domain.Enums.TaskStatus.Open));
        int otherTask = tasks.Insert(new Task(other, "keep", "", TaskDifficultyType.Easy, 5, FocusUp.Domain.Enums.TaskStatus.Open));

        Assert.Equal("x' OR 1=1 --", tasks.GetById(taskId)!.Title);
        tasks.Delete(taskId);
        Assert.Null(tasks.GetById(taskId));
        Assert.NotNull(tasks.GetById(otherTask));
        Assert.NotNull(users.GetById(user));
        Assert.NotNull(users.GetById(other));
    }

    [Fact]
    public void StreakWithoutPreviousDateStartsAndUpdatesBestStreak()
    {
        var db = TestDatabaseHelper.Db;
        int user = TestDatabaseHelper.InsertUser();
        var stats = new UserStatsRepository(db);
        stats.Insert(new UserStats(user));
        var service = new StreakService(stats, new DefaultStreakRuleStrategy());
        var start = new DateTime(2026, 12, 1, 9, 0, 0, DateTimeKind.Utc);

        service.UpdateStreak(user, start);
        Assert.Equal(1, service.GetCurrentStreak(user));
        Assert.Equal(1, service.GetBestStreak(user));
        service.UpdateStreak(user, start.AddHours(2));
        Assert.Equal(1, service.GetCurrentStreak(user));
        service.UpdateStreak(user, start.AddDays(1));
        Assert.Equal(2, service.GetCurrentStreak(user));
        Assert.Equal(2, service.GetBestStreak(user));
        service.UpdateStreak(user, start.AddDays(4));
        Assert.Equal(1, service.GetCurrentStreak(user));
        Assert.Equal(2, service.GetBestStreak(user));
    }
}
