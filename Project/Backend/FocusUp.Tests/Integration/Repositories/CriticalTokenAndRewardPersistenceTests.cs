using System.Security.Cryptography;
using System.Text;
using FocusUp.Domain.Enums;
using FocusUp.Domain.Models;
using FocusUp.Infrastructure.Repositories;

namespace FocusUp.Tests.Repositories;

public class CriticalTokenAndRewardPersistenceTests
{
    private static string Hash(string fixture) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(fixture)));

    [Fact]
    public void ResetClaimRollsBackOnPasswordWriteFailureAndOnlyConsumesOwnersTokens()
    {
        var db = TestDatabaseHelper.Db;
        var owner = TestDatabaseHelper.InsertUser();
        var other = TestDatabaseHelper.InsertUser();
        var tokens = new PasswordResetTokenRepository(db);
        var users = new UserRepository(db);
        var previousHash = users.GetById(owner)!.PasswordHash;
        var otherPreviousHash = users.GetById(other)!.PasswordHash;
        var newHash = Hash("new password fixture");
        var expires = DateTime.UtcNow.AddMinutes(10);
        var firstHash = Hash("first fixture");
        var otherHash = Hash("other fixture");
        int first = tokens.Insert(new PasswordResetToken(owner, firstHash, expires, null));
        int unrelated = tokens.Insert(new PasswordResetToken(other, otherHash, expires, null));
        Assert.True(first > 0);
        Assert.True(unrelated > 0);
        Assert.Equal(0, tokens.Insert(new PasswordResetToken(owner, Hash("throttled fixture"), expires, null)));
        Assert.Null(tokens.GetById(first)!.UsedAt);
        Assert.Equal(owner, tokens.GetById(first)!.UserId);
        Assert.Equal(firstHash, tokens.GetById(first)!.TokenHash);
        Assert.Null(tokens.GetById(int.MaxValue));

        var failure = new InvalidOperationException("Simulated password persistence failure");
        Assert.Same(failure, Assert.Throws<InvalidOperationException>(() =>
            tokens.TryCompleteReset(firstHash, (id, transaction) =>
            {
                users.UpdatePassword(id, newHash, transaction);
                throw failure;
            })));
        Assert.Null(tokens.GetById(first)!.UsedAt);
        Assert.Null(tokens.GetById(unrelated)!.UsedAt);
        Assert.Equal(previousHash, users.GetById(owner)!.PasswordHash);

        bool changed = false;
        Assert.True(tokens.TryCompleteReset(firstHash, (userId, transaction) =>
        {
            Assert.Equal(owner, userId);
            Assert.NotNull(transaction.Connection);
            users.UpdatePassword(userId, newHash, transaction);
            changed = true;
        }));
        Assert.True(changed);
        Assert.Equal(newHash, users.GetById(owner)!.PasswordHash);
        Assert.Equal(otherPreviousHash, users.GetById(other)!.PasswordHash);
        Assert.NotNull(tokens.GetById(first)!.UsedAt);
        Assert.Null(tokens.GetById(unrelated)!.UsedAt);
        Assert.False(tokens.TryCompleteReset(firstHash, (_, _) => throw new Exception("Replay callback must not execute")));
        Assert.False(tokens.TryCompleteReset(Hash("missing"), (_, _) => throw new Exception("Missing callback must not execute")));
    }

    [Fact]
    public void XpTotalsUseOwnerAndDateRangeAndRepresentNonTaskRewards()
    {
        var db = TestDatabaseHelper.Db;
        var owner = TestDatabaseHelper.InsertUser();
        var other = TestDatabaseHelper.InsertUser();
        var xp = new XPEventRepository(db);
        var now = DateTime.UtcNow;
        var first = xp.Insert(new XpEvent(owner, 10, RewardReason.ManualAdjustment));
        using (var connection = db.CreateOpenConnection())
        using (var transaction = connection.BeginTransaction())
        {
            xp.Insert(new XpEvent(owner, 15, RewardReason.StreakBonus), connection, transaction);
            xp.Insert(new XpEvent(other, 50, RewardReason.ManualAdjustment), connection, transaction);
            transaction.Commit();
        }

        var entry = xp.GetById(first)!;
        Assert.Null(entry.TaskId);
        Assert.Equal(10, entry.Amount);
        Assert.Equal(RewardReason.ManualAdjustment, entry.Reason);
        Assert.Equal(25, xp.GetTotalXpByUserId(owner, now.AddDays(-1), now.AddDays(1)));
        Assert.Equal(50, xp.GetTotalXpByUserId(other, now.AddDays(-1), now.AddDays(1)));
        Assert.Equal(0, xp.GetTotalXpByUserId(owner, now.AddDays(-100), now.AddDays(-99)));
        Assert.Equal(0, xp.GetTotalXpByUserId(int.MaxValue, now.AddDays(-1), now.AddDays(1)));
        Assert.False(xp.ExistsForTask(int.MaxValue, RewardReason.TaskCompleted));
        Assert.Equal(25, xp.GetAllByUserId(owner).Sum(item => item.Amount));
    }
}
