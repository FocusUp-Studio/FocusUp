using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using AsyncTask = System.Threading.Tasks.Task;

namespace FocusUp.Tests.Http;

public sealed class CriticalBrowserSessionBoundariesTests
{
    private static readonly string[] DuplicateOrigins = ["https://www.focusup.ch", "https://www.focusup.ch"];
    [Fact]
    public async AsyncTask MultipleOriginsAndCrossSiteFetchWithoutOriginCannotMutateCookie()
    {
        using var host = new ApiHost();
        using var account = await host.User("origin-boundary");
        var login = await account.PostAsJsonAsync("/api/auth/login",
            new { usernameOrEmail = "origin-boundary", password = "Test-Password123!" });
        login.EnsureSuccessStatusCode();
        var cookie = login.Headers.GetValues("Set-Cookie").Single().Split(';')[0];
        using var client = host.Client();

        using var duplicate = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        duplicate.Headers.TryAddWithoutValidation("Origin", DuplicateOrigins);
        duplicate.Headers.Add("Cookie", cookie);
        duplicate.Headers.Add("X-FocusUp-Request", "1");
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(duplicate)).StatusCode);

        using var crossSite = new HttpRequestMessage(HttpMethod.Post, "/api/auth/logout");
        crossSite.Headers.Add("Sec-Fetch-Site", "cross-site");
        crossSite.Headers.Add("X-FocusUp-Request", "1");
        crossSite.Headers.Add("Cookie", cookie);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.SendAsync(crossSite)).StatusCode);

        using var trustedNoMarker = new HttpRequestMessage(HttpMethod.Post, "/api/auth/forgot-password")
        {
            Content = JsonContent.Create(new { email = "origin-boundary@example.test" })
        };
        trustedNoMarker.Headers.Add("Origin", "https://www.focusup.ch");
        Assert.True((await client.SendAsync(trustedNoMarker)).IsSuccessStatusCode);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var email = await host.Mail.Sent.Reader.ReadAsync(timeout.Token);
        Assert.Equal("origin-boundary@example.test", email.Recipient);

        client.DefaultRequestHeaders.Add("Cookie", cookie);
        Assert.Equal(HttpStatusCode.OK, (await client.PostAsync("/api/auth/refresh", null)).StatusCode);
    }

    [Fact]
    public async AsyncTask ExplicitLocalLoopbackOriginWorksButUntrustedLocalHttpOriginCannotStart()
    {
        using (var host = new ApiHost("Development",
            new Dictionary<string, string> { ["Security:FrontendOrigins:0"] = "http://127.0.0.1:4711" }))
        using (var client = host.Client())
        using (var request = new HttpRequestMessage(HttpMethod.Options, "/api/tasks"))
        {
            request.Headers.Add("Origin", "http://127.0.0.1:4711");
            request.Headers.Add("Access-Control-Request-Method", "GET");
            var response = await client.SendAsync(request);
            Assert.Equal("http://127.0.0.1:4711", response.Headers.GetValues("Access-Control-Allow-Origin").Single());
        }

        using var unsafeHost = new ApiHost("Development",
            new Dictionary<string, string> { ["Security:FrontendOrigins:0"] = "http://untrusted.example.test" });
        var exception = Assert.ThrowsAny<Exception>(() => unsafeHost.Client());
        Assert.Contains("Security:FrontendOrigins", exception.ToString());
    }

    [Fact]
    public async AsyncTask CorrectlySignedTokensWithInvalidSubjectCannotUseValidSession()
    {
        string key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        using var host = new ApiHost("Development", new Dictionary<string, string> { ["Jwt:Secret"] = key });
        using var account = await host.User("subject-boundary");
        var valid = new JwtSecurityTokenHandler().ReadJwtToken(account.DefaultRequestHeaders.Authorization!.Parameter);
        string sid = valid.Claims.Single(claim => claim.Type == "sid").Value;
        var signing = new SigningCredentials(new SymmetricSecurityKey(Encoding.UTF8.GetBytes(key)), SecurityAlgorithms.HmacSha256);
        using var client = host.Client();
        foreach (string? subject in new string?[] { null, "not-an-id", "-1", "0", "9999999999999999999" })
        {
            var claims = new List<Claim> { new("sid", sid) };
            if (subject is not null)
                claims.Add(new Claim(JwtRegisteredClaimNames.Sub, subject));
            var token = new JwtSecurityToken("focusup-tests", "test-client", claims, expires: DateTime.UtcNow.AddMinutes(1), signingCredentials: signing);
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(token));
            var response = await client.GetAsync("/api/auth/me");
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.DoesNotContain("error_description", response.Headers.WwwAuthenticate.Single().ToString());
        }
        Assert.Equal(HttpStatusCode.OK, (await account.GetAsync("/api/auth/me")).StatusCode);
    }
}
