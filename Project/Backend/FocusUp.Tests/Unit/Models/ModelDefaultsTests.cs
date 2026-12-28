namespace FocusUp.Tests.Models;

public class ModelDefaultsTests
{
    [Fact]
    public void ParameterlessModelsHaveNonNullStringsAndRemainInvalid()
    {
        var user = new User();
        var category = new Category();
        var badge = new Badge();
        var task = new Task();

        Assert.Equal(string.Empty, user.Username);
        Assert.Equal(string.Empty, user.Email);
        Assert.Equal(string.Empty, user.PasswordHash);
        Assert.Equal(string.Empty, category.Name);
        Assert.Equal(string.Empty, category.Color);
        Assert.Equal(string.Empty, badge.Name);
        Assert.Equal(string.Empty, badge.Description);
        Assert.Equal(string.Empty, badge.PrimaryColor);
        Assert.Equal(string.Empty, badge.SecondaryColor);
        Assert.Equal(string.Empty, task.Title);
        Assert.Equal(string.Empty, task.Description);

        Assert.False(user.ValidateData());
        Assert.False(category.ValidateData());
        Assert.False(badge.ValidateData());
        Assert.False(task.ValidateData());
    }

    [Fact]
    public void UserUsesBaseModelIdentitySetter()
    {
        var user = new User("test-user", "test@example.test", "example-hash");

        user.SetId(42);

        Assert.Equal(42, user.Id);
    }
}
