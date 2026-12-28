using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AsyncTask = System.Threading.Tasks.Task;

namespace FocusUp.Tests.Http;

public class TransportTests
{
    [Theory]
    [InlineData("http://localhost:5173", true)]
    [InlineData("https://unrelated.example", false)]
    public async AsyncTask CorsPreflightAllowsConfiguredFrontend(string origin, bool allowed)
    {
        using var host = new ApiHost();
        using var client = host.Client();
        var request = new HttpRequestMessage(HttpMethod.Options, "/api/tasks");
        request.Headers.Add("Origin", origin);
        request.Headers.Add("Access-Control-Request-Method", "POST");
        var response = await client.SendAsync(request);
        Assert.Equal(allowed, response.Headers.TryGetValues("Access-Control-Allow-Origin", out var origins));
        if (allowed) Assert.Equal(origin, Assert.Single(origins!));
    }

    [Fact]
    public async AsyncTask ExpiredRefreshCookieCannotStartNewSession()
    {
        using var host = new ApiHost();
        using var user = await host.User("anna");
        var login = await user.PostAsJsonAsync("/api/auth/login", new { usernameOrEmail = "anna", password = "Test-Password123!" });
        login.EnsureSuccessStatusCode();
        host.Db.GetConnection();
        host.Db.ExecuteNonQuery("UPDATE UserRefreshToken SET expires_at='2000-01-01'");
        using var client = host.Client();
        client.DefaultRequestHeaders.Add("Cookie", login.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync("/api/auth/refresh", null)).StatusCode);
    }
}
