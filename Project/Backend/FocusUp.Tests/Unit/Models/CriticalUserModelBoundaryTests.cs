namespace FocusUp.Tests.Models;

public class CriticalUserModelBoundaryTests
{
    [Theory]
    [InlineData("", "member@example.test", "fixture-hash")]
    [InlineData("member", "", "fixture-hash")]
    [InlineData("member", "member@example.test", " ")]
    public void UserCannotRepresentBlankIdentityOrCredential(string username, string email, string hash)
    {
        Assert.False(new User(username, email, hash).ValidateData());
        Assert.True(new User("member", "member@example.test", "fixture-hash").ValidateData());
    }

    [Fact]
    public void ProfileAndPasswordMutationsPreserveIdentityAndExplicitUpdateTimestamp()
    {
        var user = new User("member", "member@example.test", "old-fixture-hash");
        user.SetId(10);
        var before = new DateTime(2026, 1, 1);
        user.SetUpdatedAt(before);
        user.UpdateProfile("renamed", "new@example.test");
        Assert.Equal(10, user.Id);
        Assert.Equal("renamed", user.Username);
        Assert.Equal("new@example.test", user.Email);
        Assert.Equal("old-fixture-hash", user.PasswordHash);
        user.ChangePassword("new-fixture-hash");
        Assert.Equal("new-fixture-hash", user.PasswordHash);
        user.UpdateDate();
        Assert.True(user.UpdatedAt > before);
        Assert.True(user.ValidateData());
    }
}
