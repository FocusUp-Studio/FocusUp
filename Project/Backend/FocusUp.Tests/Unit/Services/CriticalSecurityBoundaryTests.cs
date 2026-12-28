using FocusUp.Application.Services.Auth;

namespace FocusUp.Tests.Services;

public class CriticalSecurityBoundaryTests
{
    private sealed class ManualClock : TimeProvider
    {
        private long timestamp;
        public override long TimestampFrequency => TimeSpan.TicksPerSecond;
        public override long GetTimestamp() => timestamp;
        public void Advance(TimeSpan elapsed) => timestamp += elapsed.Ticks;
    }

    [Fact]
    public void LoginReservationsNormalizeIdentityAndExpireWithoutReleasingTheNewWindow()
    {
        var clock = new ManualClock();
        var throttle = new AuthRequestThrottle(clock);
        Assert.True(throttle.TryBeginLogin("  Alice@example.test ", out var oldSuccess));
        for (int i = 0; i < 4; i++)
            Assert.True(throttle.TryBeginLogin("alice@EXAMPLE.test", out _));
        Assert.False(throttle.TryBeginLogin("ALICE@example.test", out var denied));
        denied();
        Assert.False(throttle.TryBeginLogin("alice@example.test", out _));

        clock.Advance(TimeSpan.FromMinutes(1) - TimeSpan.FromTicks(1));
        Assert.False(throttle.TryBeginLogin("alice@example.test", out _));
        clock.Advance(TimeSpan.FromTicks(1));
        Assert.True(throttle.TryBeginLogin("alice@example.test", out var currentSuccess));
        for (int i = 0; i < 4; i++)
            Assert.True(throttle.TryBeginLogin("alice@example.test", out _));
        oldSuccess();
        Assert.False(throttle.TryBeginLogin("alice@example.test", out _));
        currentSuccess();
        Assert.True(throttle.TryBeginLogin("alice@example.test", out _));
        Assert.False(throttle.TryBeginLogin("alice@example.test", out _));
    }

    [Fact]
    public void RegistrationAndPasswordResetHaveIndependentFixedWindowLimits()
    {
        var clock = new ManualClock();
        var throttle = new AuthRequestThrottle(clock);
        for (int i = 0; i < 5; i++)
            Assert.True(throttle.TryRegister("alice@example.test"));
        Assert.False(throttle.TryRegister(" Alice@example.test "));
        for (int i = 0; i < 3; i++)
            Assert.True(throttle.TryForgotPassword("ALICE@example.test"));
        Assert.False(throttle.TryForgotPassword("alice@example.test"));

        clock.Advance(TimeSpan.FromMinutes(10));
        Assert.True(throttle.TryRegister("alice@example.test"));
        Assert.False(throttle.TryForgotPassword("alice@example.test"));
        clock.Advance(TimeSpan.FromMinutes(5));
        Assert.True(throttle.TryForgotPassword("alice@example.test"));
    }

    [Fact]
    public void LegacyPasswordVerificationRejectsCorruptAndAmbiguousInputsWithoutUpgrade()
    {
        var hasher = new PasswordHasher();
        var password = new string('a', 72);
        var legacyHash = BCrypt.Net.BCrypt.HashPassword(password, workFactor: 4);
        Assert.True(hasher.PasswordVerify(password, legacyHash, out var upgrade));
        Assert.True(upgrade);
        Assert.False(hasher.PasswordVerify(password + "suffix", legacyHash, out upgrade));
        Assert.False(upgrade);
        Assert.False(hasher.PasswordVerify("bad\0input", legacyHash, out upgrade));
        Assert.False(upgrade);
        Assert.False(hasher.PasswordVerify(password, "$2a$invalid", out upgrade));
        Assert.False(upgrade);
        Assert.False(hasher.PasswordVerify("wrong", legacyHash, out upgrade));
        Assert.False(upgrade);
    }
}
