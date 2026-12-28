using FocusUp.Application.Services;
using FocusUp.Application.Services.Auth;
using FocusUp.Application.Strategies;
using FocusUp.Common.Exceptions;
using FocusUp.Domain.Enums;
using FocusUp.Domain.Models;
using FocusUp.Infrastructure.Repositories;
using System.Security.Cryptography;
using System.Text;
using TaskStatus = FocusUp.Domain.Enums.TaskStatus;

namespace FocusUp.Tests.Services;

/// <summary>
/// Real isolated SQLite tests for security and reward persistence boundaries.
/// No production credentials, services or databases are used.
/// </summary>
public class CriticalPersistenceCoverageTests
{
    private static string FixtureHash()
        => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(Guid.NewGuid().ToString())));

    private static Task CreateTask(int userId, TaskStatus status = TaskStatus.Open)
        => new Task(userId, "Fixture task", "Example", TaskDifficultyType.Easy, 30, status);

    [Fact]
    public void UserStatisticsRoundTripDoesNotUpdateAnotherUsersCounters()
    {
        var db = TestDatabaseHelper.Db;
        int owner = TestDatabaseHelper.InsertUser();
        int other = TestDatabaseHelper.InsertUser();
        var repository = new UserStatsRepository(db);
        var service = new UserStatsService(repository);
        Assert.False(repository.ExistsByUserId(owner));
        int id = service.InitializeUserStats(owner);
        service.InitializeUserStats(other);
        Assert.True(repository.ExistsByUserId(owner));
        Assert.Null(repository.GetById(int.MaxValue));
        Assert.Null(service.GetUserStats(int.MaxValue));

        var stats = repository.GetById(id)!;
        Assert.Equal(owner, stats.UserId);
        Assert.Null(stats.LastActiveAt);
        Assert.Null(stats.StreakLastDate);
        stats.AddXp(30);
        stats.IncrementTasksOpen();
        repository.Update(stats);
        repository.UpdateTaskCounters(owner, 2, 1);
        service.UpdateLastactive(owner);

        var reloaded = service.GetUserStats(owner)!;
        Assert.Equal(30, reloaded.TotalXp);
        Assert.Equal(2, reloaded.TasksDone);
        Assert.Equal(1, reloaded.TasksOpen);
        Assert.NotNull(reloaded.LastActiveAt);
        Assert.Equal(0, service.GetUserStats(other)!.TotalXp);
        Assert.Equal(0, service.GetUserStats(other)!.TasksDone);

        repository.DeleteByUserId(owner);
        Assert.False(repository.ExistsByUserId(owner));
        Assert.True(repository.ExistsByUserId(other));
    }

    [Fact]
    public void PersistedStreakDoesNotIncreaseTwiceInOneDayAndRetainsBestAfterGap()
    {
        var db = TestDatabaseHelper.Db;
        int owner = TestDatabaseHelper.InsertUser();
        var repository = new UserStatsRepository(db);
        repository.Insert(new UserStats(owner));
        DateTime date = new(2026, 4, 16, 9, 0, 0);
        repository.UpdateStreak(owner, 3, 4, date);
        var service = new StreakService(repository, new DefaultStreakRuleStrategy());

        service.UpdateStreak(owner, date.AddHours(1));
        Assert.Equal(3, service.GetCurrentStreak(owner));
        Assert.Equal(4, service.GetBestStreak(owner));
        service.UpdateStreak(owner, date.AddDays(1));
        Assert.Equal(4, service.GetCurrentStreak(owner));
        service.UpdateStreak(owner, date.AddDays(4));
        Assert.Equal(1, service.GetCurrentStreak(owner));
        Assert.Equal(4, service.GetBestStreak(owner));
        Assert.Equal(date.AddDays(4), repository.GetByUserId(owner)!.StreakLastDate);

        Assert.Throws<UserStatsNotFoundException>(() => service.UpdateStreak(int.MaxValue, date));
        Assert.Throws<UserStatsNotFoundException>(() => service.GetCurrentStreak(int.MaxValue));
        Assert.Throws<UserStatsNotFoundException>(() => service.GetBestStreak(int.MaxValue));
    }

    [Fact]
    public void TaskQueriesAndCountsStayScopedToTheirOwner()
    {
        var db = TestDatabaseHelper.Db;
        int owner = TestDatabaseHelper.InsertUser();
        int other = TestDatabaseHelper.InsertUser();
        var tasks = new TaskRepository(db);
        int one = tasks.Insert(CreateTask(owner));
        int two = tasks.Insert(CreateTask(owner, TaskStatus.InProgress));
        int complete = tasks.Insert(CreateTask(owner));
        int foreign = tasks.Insert(CreateTask(other));
        var completedAt = new DateTime(2026, 4, 16, 9, 0, 0);
        tasks.UpdateStatus(complete, TaskStatus.Completed, completedAt);

        Assert.True(tasks.Exists(complete));
        Assert.False(tasks.Exists(int.MaxValue));
        Assert.Equal(new[] { one, two }.Order(), tasks.GetOpenByUserId(owner).Select(t => t.Id).Order());
        Assert.Equal(complete, Assert.Single(tasks.GetCompletedByUserId(owner)).Id);
        Assert.Equal(completedAt, tasks.GetById(complete)!.CompletedAt);
        Assert.Equal(2, tasks.CountOpenTasks(owner));
        Assert.Equal(1, tasks.CountCompletedTasks(owner));
        Assert.Equal(foreign, Assert.Single(tasks.GetOpenByUserId(other)).Id);
        Assert.Empty(tasks.GetCompletedByUserId(other));
        Assert.Empty(tasks.GetOpenByUserId(int.MaxValue));
        tasks.UpdateStatus(two, TaskStatus.Open, null);
        Assert.Null(tasks.GetById(two)!.CompletedAt);
    }

    [Fact]
    public void TransactionalXpAwardRollsBackBothTheLedgerAndTotal()
    {
        var db = TestDatabaseHelper.Db;
        int owner = TestDatabaseHelper.InsertUser();
        int other = TestDatabaseHelper.InsertUser();
        var stats = new UserStatsRepository(db);
        stats.Insert(new UserStats(owner));
        stats.Insert(new UserStats(other));
        var tasks = new TaskRepository(db);
        var xpEvents = new XPEventRepository(db);
        var service = new XPService(xpEvents, stats, new DefaultXpCalculationStrategy());
        int taskId = tasks.Insert(CreateTask(owner));
        var task = tasks.GetById(taskId)!;

        Assert.Equal(0, service.GetTotalXP(owner));
        Assert.False(service.HasXPEventForTask(taskId, RewardReason.TaskCompleted));

        using (var connection = db.CreateOpenConnection())
        using (var transaction = connection.BeginTransaction())
        {
            Assert.Equal(25, service.AwardXP(task, 25, RewardReason.TaskCompleted, connection, transaction));
            transaction.Rollback();
        }

        Assert.Equal(0, service.GetTotalXP(owner));
        Assert.Empty(xpEvents.GetAllByTaskId(taskId));
        using (var connection = db.CreateOpenConnection())
        using (var transaction = connection.BeginTransaction())
        {
            service.AwardXP(task, 25, RewardReason.TaskCompleted, connection, transaction);
            transaction.Commit();
        }

        var reward = Assert.Single(xpEvents.GetAllByUserId(owner));
        Assert.Equal(taskId, reward.TaskId);
        Assert.Equal(25, reward.Amount);
        Assert.Equal(reward.Id, xpEvents.GetById(reward.Id)!.Id);
        Assert.Null(xpEvents.GetById(int.MaxValue));
        Assert.Single(xpEvents.GetRecentByUserId(owner, 1));
        Assert.Equal(25, xpEvents.GetTotalXpByUserId(owner));
        Assert.True(service.HasXPEventForTask(taskId, RewardReason.TaskCompleted));
        Assert.False(service.HasXPEventForTask(taskId, RewardReason.StreakBonus));
        Assert.Empty(xpEvents.GetAllByUserId(other));
        Assert.Equal(0, service.GetTotalXP(other));
        Assert.Throws<UserStatsNotFoundException>(() => service.GetTotalXP(int.MaxValue));
    }

    [Fact]
    public void TransactionalRewardsFailSafelyWhenUserStatisticsAreMissing()
    {
        var db = TestDatabaseHelper.Db;
        int owner = TestDatabaseHelper.InsertUser();
        var stats = new UserStatsRepository(db);
        var tasks = new TaskRepository(db);
        var events = new XPEventRepository(db);
        var awards = new UserBadgeRepository(db);
        var xp = new XPService(events, stats, new DefaultXpCalculationStrategy());
        var badges = new BadgeService(stats, new BadgeRepository(db), awards, [], tasks);
        int taskId = tasks.Insert(CreateTask(owner));
        var task = tasks.GetById(taskId)!;
        Assert.False(stats.ExistsByUserId(owner));

        using (var connection = db.CreateOpenConnection())
        using (var transaction = connection.BeginTransaction())
        {
            Assert.Throws<UserStatsNotFoundException>(() =>
                xp.AwardXP(task, 25, RewardReason.TaskCompleted, connection, transaction));
            transaction.Rollback();
        }
        Assert.Empty(events.GetAllByTaskId(taskId));

        using (var connection = db.CreateOpenConnection())
        using (var transaction = connection.BeginTransaction())
        {
            Assert.Throws<UserStatsNotFoundException>(() =>
                badges.CheckAndAwardBadges(owner, connection, transaction));
            transaction.Rollback();
        }
        Assert.Empty(awards.GetByUserId(owner));
        Assert.False(stats.ExistsByUserId(owner));
        Assert.Equal(TaskStatus.Open, tasks.GetById(taskId)!.Status);
    }

    [Fact]
    public void HistoricalTaskRewardPreventsReawardEvenWhenStatusIsStillOpen()
    {
        var db = TestDatabaseHelper.Db;
        int owner = TestDatabaseHelper.InsertUser();
        var stats = new UserStatsRepository(db);
        stats.Insert(new UserStats(owner));
        var tasks = new TaskRepository(db);
        var events = new XPEventRepository(db);
        var logs = new TaskLogRepository(db);
        var badges = new BadgeService(stats, new BadgeRepository(db), new UserBadgeRepository(db), [], tasks);
        var service = new TaskCompletionService(
            tasks,
            new XPService(events, stats, new DefaultXpCalculationStrategy()),
            new StreakService(stats, new DefaultStreakRuleStrategy()),
            badges, stats, events, logs, db);
        int taskId = tasks.Insert(CreateTask(owner));

        Assert.True(service.CanCompleteTask(taskId, owner));
        Assert.False(service.IsAlreadyCompleted(taskId));
        int logId = logs.Insert(new TaskLog(owner, taskId, RewardReason.TaskCompleted, 25));
        Assert.Equal(taskId, logs.GetById(logId)!.TaskId);
        Assert.Null(logs.GetById(int.MaxValue));
        Assert.Single(logs.GetAllByUserId(owner));

        Assert.False(service.CanCompleteTask(taskId, owner));
        Assert.Throws<TaskAlreadyCompletedException>(() => service.CompleteTask(taskId, owner));
        Assert.Empty(events.GetAllByTaskId(taskId));
        Assert.Equal(0, stats.GetByUserId(owner)!.TotalXp);
        Assert.Equal(TaskStatus.Open, tasks.GetById(taskId)!.Status);
    }

    [Fact]
    public void BadgeDefinitionAndAwardQueriesPreserveOwnership()
    {
        var db = TestDatabaseHelper.Db;
        int owner = TestDatabaseHelper.InsertUser();
        int other = TestDatabaseHelper.InsertUser();
        var stats = new UserStatsRepository(db);
        var definitions = new BadgeRepository(db);
        var awards = new UserBadgeRepository(db);
        var service = new BadgeService(stats, definitions, awards, [new TotalXpBadgeRule()], new TaskRepository(db));
        var definition = new Badge("Fixture badge", "Reward", BadgeRuleType.xp_total, 50, BadgeRarity.Common, "#FFFFFF", "#000000");

        Assert.False(service.ExistsBadgeByName(definition.Name));
        int id = service.CreateBadge(definition);
        Assert.True(service.ExistsBadgeByName(definition.Name));
        var persisted = service.GetBadgeById(id)!;
        persisted.Rename("Renamed fixture badge");
        persisted.NewDescription("Updated reward");
        persisted.UpdateRule(BadgeRuleType.xp_total, 60);
        service.UpdateBadge(persisted);
        Assert.Equal(id, Assert.Single(service.GetBadgesByRuleType(BadgeRuleType.xp_total)).Id);
        Assert.Equal(60, service.GetBadgeById(id)!.RuleValue);
        Assert.True(service.GetBadgeById(id)!.ValidateData());

        Assert.False(service.HasBadge(owner, id));
        int awardId = awards.Insert(new UserBadge(owner, id, DateTime.Now));
        Assert.True(service.HasBadge(owner, id));
        Assert.False(service.HasBadge(other, id));
        Assert.Equal(owner, awards.GetById(awardId)!.UserId);
        Assert.Null(awards.GetById(int.MaxValue));
        Assert.Equal(owner, Assert.Single(awards.GetByBadgeId(id)).UserId);
        Assert.Equal(id, Assert.Single(service.GetUnlockedBadges(owner)).Id);
        Assert.Empty(service.GetUnlockedBadges(other));
        Assert.Equal(id, Assert.Single(service.GetLockedBadges(other)).Id);

        service.DeleteBadge(id);
        Assert.Null(service.GetBadgeById(id));
        Assert.False(awards.Exists(owner, id));
    }

    [Fact]
    public void RefreshCreationRejectsStaleVerifiedCredentials()
    {
        var db = TestDatabaseHelper.Db;
        int owner = TestDatabaseHelper.InsertUser();
        var tokens = new UserRefreshTokenRepository(db);
        var missing = new UserRefreshToken(owner, FixtureHash(), DateTime.UtcNow.AddHours(2));
        Assert.False(tokens.TryCreateSession(missing, "stale-fixture-hash", null));
        Assert.Null(tokens.GetByToken(missing.TokenHash));

        var valid = new UserRefreshToken(owner, FixtureHash(), DateTime.UtcNow.AddHours(2));
        Assert.True(tokens.TryCreateSession(valid, "hash", "upgraded-fixture-hash"));
        Assert.Equal("upgraded-fixture-hash", new UserRepository(db).GetById(owner)!.PasswordHash);
        Assert.Equal(valid.SessionId, tokens.GetById(valid.Id)!.SessionId);
        Assert.True(tokens.IsActiveForUser(valid.SessionId, owner));
    }

    [Fact]
    public void RevokingRotatedRefreshFamilyDoesNotRevokeAnotherUsersSession()
    {
        var db = TestDatabaseHelper.Db;
        int owner = TestDatabaseHelper.InsertUser();
        int other = TestDatabaseHelper.InsertUser();
        var repository = new UserRefreshTokenRepository(db);
        DateTime expiry = DateTime.UtcNow.AddHours(2);
        var original = new UserRefreshToken(owner, FixtureHash(), expiry);
        int originalId = repository.Insert(original);
        var otherToken = new UserRefreshToken(other, FixtureHash(), expiry, original.SessionId);
        repository.Insert(otherToken);

        repository.RevokeSession(original.SessionId, int.MaxValue);
        Assert.True(repository.IsActiveForUser(original.SessionId, owner));
        var replacement = repository.TryRotate(original.TokenHash, FixtureHash())!;
        Assert.Equal(original.SessionId, replacement.SessionId);
        Assert.Equal(expiry, replacement.ExpiresAt);
        Assert.Null(repository.TryRotate(original.TokenHash, FixtureHash()));
        Assert.True(repository.GetById(originalId)!.IsRevoked());
        Assert.True(repository.GetByToken(replacement.TokenHash)!.IsActive());
        Assert.Null(repository.GetById(int.MaxValue));

        repository.RevokeByHash(original.TokenHash);
        Assert.False(repository.IsActiveForUser(original.SessionId, owner));
        Assert.False(repository.GetByToken(replacement.TokenHash)!.IsActive());
        Assert.True(repository.IsActiveForUser(original.SessionId, other));

        var expired = new UserRefreshToken(owner, FixtureHash(), DateTime.UtcNow.AddMinutes(-1));
        repository.Insert(expired);
        Assert.True(repository.GetByToken(expired.TokenHash)!.IsExpired());
        Assert.Null(repository.TryRotate(expired.TokenHash, FixtureHash()));
    }

    [Fact]
    public void UserProfileChangeAndPasswordTransactionAreBoundToSelectedAccount()
    {
        var db = TestDatabaseHelper.Db;
        int owner = TestDatabaseHelper.InsertUser();
        int other = TestDatabaseHelper.InsertUser();
        var repository = new UserRepository(db);
        var service = new UserService(repository);
        Assert.Throws<UserNotFoundException>(() => service.UpdateProfile(int.MaxValue, "missing", "missing@example.test"));
        service.UpdateProfile(owner, "UpdatedFixture", "updated@example.test");
        Assert.Equal(owner, service.GetUserByUsername("UpdatedFixture")!.Id);
        Assert.Equal(owner, service.GetUserByEmail("updated@example.test")!.Id);
        Assert.True(service.UsernameExists("UpdatedFixture"));
        Assert.True(service.EmailExists("updated@example.test"));
        Assert.NotEqual("UpdatedFixture", service.GetUserById(other)!.Username);

        using (var connection = db.CreateOpenConnection())
        using (var transaction = connection.BeginTransaction())
        {
            service.ChangePassword(owner, "Fixture-password-only", transaction);
            transaction.Rollback();
        }

        Assert.Equal("hash", repository.GetById(owner)!.PasswordHash);
        using (var connection = db.CreateOpenConnection())
        using (var transaction = connection.BeginTransaction())
        {
            service.ChangePassword(owner, "Fixture-password-only", transaction);
            transaction.Commit();
        }
        Assert.True(new PasswordHasher().PasswordVerify("Fixture-password-only", repository.GetById(owner)!.PasswordHash));
        Assert.Equal("hash", repository.GetById(other)!.PasswordHash);
    }
}
