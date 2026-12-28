namespace FocusUp.Tests.Http;

public class CriticalStartupConfigurationTests
{
    [Theory]
    [InlineData("Jwt:Issuer", "", "Jwt:Issuer")]
    [InlineData("Jwt:Audience", "", "Jwt:Audience")]
    [InlineData("Jwt:Secret", " ", "Jwt:Secret")]
    [InlineData("Resend:ApiKey", "", "Resend:ApiKey")]
    [InlineData("Resend:ApiKey", "not-a-provider-key", "Resend:ApiKey")]
    [InlineData("Resend:ApiKey", "re_short", "Resend:ApiKey")]
    [InlineData("Security:FrontendOrigins:0", "https://example.test/path", "Security:FrontendOrigins")]
    [InlineData("Security:FrontendOrigins:0", "https://*.example.test", "Security:FrontendOrigins")]
    [InlineData("Security:FrontendOrigins:0", "https://user@example.test", "Security:FrontendOrigins")]
    [InlineData("Security:FrontendOrigins:0", "http://example.test", "Security:FrontendOrigins")]
    [InlineData("Security:FrontendOrigins:0", "http://localhost:5173", "Security:FrontendOrigins")]
    [InlineData("Security:FrontendOrigins:0", "not-a-uri", "Security:FrontendOrigins")]
    [InlineData("ConnectionStrings:DefaultConnection", "Data Source=relative-test.sqlite", "DefaultConnection")]
    [InlineData("ConnectionStrings:DefaultConnection", "Data Source=;Mode=Memory", "DefaultConnection")]
    public void UnsafeDeploymentConfigurationPreventsStartup(string setting, string value, string expected)
    {
        using var host = new ApiHost("Production", new Dictionary<string, string> { [setting] = value });
        var failure = Assert.ThrowsAny<Exception>(() => host.Client());
        Assert.Contains(expected, failure.ToString());
        if (!string.IsNullOrWhiteSpace(value))
            Assert.DoesNotContain(value, failure.Message);
    }
}
