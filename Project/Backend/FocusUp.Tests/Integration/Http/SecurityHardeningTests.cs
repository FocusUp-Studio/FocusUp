using System.IdentityModel.Tokens.Jwt;
using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using FocusUp.Application.Services.Auth;
using Microsoft.IdentityModel.Tokens;
using AsyncTask = System.Threading.Tasks.Task;

namespace FocusUp.Tests.Http;

public class SecurityHardeningTests
{
    private static async System.Threading.Tasks.Task<(string Cookie, string Access)> Login(ApiHost host, string user)
    {
        using var client = host.Client();
        var login = await client.PostAsJsonAsync("/api/auth/login",
            new { usernameOrEmail = user, password = "Test-Password123!" });
        login.EnsureSuccessStatusCode();
        var token = (await login.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
        return (login.Headers.GetValues("Set-Cookie").Single().Split(';')[0], token);
    }

    private static HttpClient Session(ApiHost host, string cookie, string? access = null)
    {
        var client = host.Client();
        client.DefaultRequestHeaders.Add("Cookie", cookie);
        if (access != null)
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", access);
        return client;
    }

    [Fact]
    public async AsyncTask RefreshRotationIsAtomicAndLogoutRevokesTheFamily()
    {
        using var host = new ApiHost();
        using var unrelatedSession = await host.User("alice");
        var login = await Login(host, "alice");
        using var first = Session(host, login.Cookie, login.Access);
        using var second = Session(host, login.Cookie, login.Access);

        var both = await AsyncTask.WhenAll(first.PostAsync("/api/auth/refresh", null),
            second.PostAsync("/api/auth/refresh", null)).WaitAsync(TimeSpan.FromSeconds(15));
        Assert.Equal(new[] { HttpStatusCode.OK, HttpStatusCode.Unauthorized }, both.Select(r => r.StatusCode).Order());
        var winner = both.Single(r => r.IsSuccessStatusCode);
        var newAccess = (await winner.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("newAccessToken").GetString()!;
        var newCookie = winner.Headers.GetValues("Set-Cookie").Single().Split(';')[0];

        var reader = new JwtSecurityTokenHandler();
        var oldJwt = reader.ReadJwtToken(login.Access);
        var newJwt = reader.ReadJwtToken(newAccess);
        Assert.Equal(oldJwt.Claims.Single(c => c.Type == "sid").Value, newJwt.Claims.Single(c => c.Type == "sid").Value);
        Assert.Equal(15, (newJwt.ValidTo - newJwt.ValidFrom).TotalMinutes, 0);
        Assert.DoesNotContain(newJwt.Claims, c => c.Type == "email");

        using var renewed = Session(host, newCookie, newAccess);
        Assert.Equal(HttpStatusCode.OK, (await renewed.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await first.GetAsync("/api/auth/me")).StatusCode);
        host.Db.GetConnection();
        Assert.Equal(2L, host.Db.ExecuteScalar("SELECT COUNT(*) FROM UserRefreshToken WHERE revoked_at IS NULL"));
        Assert.Equal(1L, host.Db.ExecuteScalar("""
            SELECT COUNT(*) FROM (
                SELECT session_id FROM UserRefreshToken GROUP BY session_id
                HAVING COUNT(*) = 2 AND COUNT(DISTINCT expires_at) = 1
            )
            """));

        // Logout using the old cookie must also revoke its current descendant.
        (await first.PostAsync("/api/auth/logout", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await first.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await renewed.GetAsync("/api/auth/me")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await renewed.PostAsync("/api/auth/refresh", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await unrelatedSession.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async AsyncTask PasswordResetRevokesAllAccessAndRefreshTokens()
    {
        using var host = new ApiHost();
        using var originalSession = await host.User("alice");
        var login1 = await Login(host, "alice");
        var login2 = await Login(host, "alice");
        using var first = Session(host, login1.Cookie, login1.Access);
        using var second = Session(host, login2.Cookie, login2.Access);

        (await first.PostAsJsonAsync("/api/auth/forgot-password", new { email = "alice@example.test" })).EnsureSuccessStatusCode();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var mail = await host.Mail.Sent.Reader.ReadAsync(timeout.Token);
        var match = Regex.Match(mail.Body, @"[#]token=([A-Fa-f0-9]+)");
        Assert.True(match.Success);
        var body = new { token = match.Groups[1].Value, newPassword = "Changed-Password123!" };
        (await first.PostAsJsonAsync("/api/auth/reset-password", body)).EnsureSuccessStatusCode();

        foreach (var client in new[] { first, second, originalSession })
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
        foreach (var client in new[] { first, second })
            Assert.Equal(HttpStatusCode.Unauthorized, (await client.PostAsync("/api/auth/refresh", null)).StatusCode);
        host.Db.GetConnection();
        Assert.Equal(0L, host.Db.ExecuteScalar("SELECT COUNT(*) FROM UserRefreshToken WHERE revoked_at IS NULL"));
    }

    [Fact]
    public async AsyncTask LegacyRefreshCookieCanUpgradeWithoutLegacyBearerAccess()
    {
        using var host = new ApiHost();
        using var user = await host.User("legacy");
        string raw = Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(64));
        var me = await user.GetFromJsonAsync<JsonElement>("/api/auth/me");
        int userId = me.GetProperty("id").GetInt32();

        using (var cmd = host.Db.GetConnection().CreateCommand())
        {
            cmd.CommandText = """
                INSERT INTO UserRefreshToken(user_id,token_hash,expires_at)
                VALUES($user,$hash,$expires);
                """;
            cmd.Parameters.AddWithValue("$user", userId);
            cmd.Parameters.AddWithValue("$hash", Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(raw))));
            cmd.Parameters.AddWithValue("$expires", DateTime.UtcNow.AddDays(10));
            Assert.Equal(1, cmd.ExecuteNonQuery());
        }

        var legacy = new JwtSecurityToken(
            issuer: "focusup-tests", audience: "test-client",
            claims: [new(JwtRegisteredClaimNames.Sub, userId.ToString())],
            expires: DateTime.UtcNow.AddMinutes(10),
            signingCredentials: new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes("focusup-integration-tests-only-0123456789abcdef")),
                SecurityAlgorithms.HmacSha256));
        using var old = Session(host, "refreshToken=" + raw, new JwtSecurityTokenHandler().WriteToken(legacy));
        Assert.Equal(HttpStatusCode.Unauthorized, (await old.GetAsync("/api/auth/me")).StatusCode);
        var refresh = await old.PostAsync("/api/auth/refresh", null);
        refresh.EnsureSuccessStatusCode();
        string access = (await refresh.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("newAccessToken").GetString()!;
        var cookies = refresh.Headers.GetValues("Set-Cookie").ToArray();
        Assert.Contains(cookies, value => value.StartsWith("refreshToken=;", StringComparison.Ordinal));
        string newCookie = cookies.Single(value => value.StartsWith("__Host-focusup-refresh=", StringComparison.Ordinal));
        using var migrated = Session(host, newCookie.Split(';')[0], access);
        Assert.Equal(HttpStatusCode.OK, (await migrated.GetAsync("/api/auth/me")).StatusCode);
    }

    [Theory]
    [InlineData("https://unrelated.example")]
    [InlineData("null")]
    public async AsyncTask UntrustedBrowserCannotRotateOrRevokeCookie(string origin)
    {
        using var host = new ApiHost();
        using var user = await host.User("alice");
        var login = await Login(host, "alice");
        using var attacker = Session(host, login.Cookie);
        attacker.DefaultRequestHeaders.Add("Origin", origin);
        attacker.DefaultRequestHeaders.Add("X-FocusUp-Request", "1");
        Assert.Equal(HttpStatusCode.Forbidden, (await attacker.PostAsync("/api/auth/refresh", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await attacker.PostAsync("/api/auth/logout", null)).StatusCode);
        using var legitimate = Session(host, login.Cookie, login.Access);
        legitimate.DefaultRequestHeaders.Add("Origin", "https://www.focusup.ch");
        // Trusted origin alone is insufficient for a cookie-bound browser POST.
        Assert.Equal(HttpStatusCode.Forbidden, (await legitimate.PostAsync("/api/auth/refresh", null)).StatusCode);
        legitimate.DefaultRequestHeaders.Add("X-FocusUp-Request", "1");
        (await legitimate.PostAsync("/api/auth/refresh", null)).EnsureSuccessStatusCode();
    }

    [Fact]
    public async AsyncTask ProductionDisablesLocalOriginAndSwaggerAndAddsSecurityHeaders()
    {
        using var host = new ApiHost("Production");
        using var client = host.Client();
        var request = new HttpRequestMessage(HttpMethod.Options, "/api/tasks");
        request.Headers.Add("Origin", "http://localhost:5173");
        request.Headers.Add("Access-Control-Request-Method", "POST");
        var preflight = await client.SendAsync(request);
        Assert.False(preflight.Headers.Contains("Access-Control-Allow-Origin"));

        var response = await client.GetAsync("/api/tasks");
        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        Assert.Equal("no-store", response.Headers.GetValues("Cache-Control").Single());
        Assert.Equal("nosniff", response.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", response.Headers.GetValues("X-Frame-Options").Single());
        Assert.Equal("no-referrer", response.Headers.GetValues("Referrer-Policy").Single());
        Assert.Equal("max-age=31536000; includeSubDomains", response.Headers.GetValues("Strict-Transport-Security").Single());
        Assert.False((await client.GetAsync("/swagger/v1/swagger.json")).IsSuccessStatusCode);
        var unauthorized = response.Headers.WwwAuthenticate.Single().ToString();
        Assert.DoesNotContain("error_description", unauthorized);
    }

    [Fact]
    public async AsyncTask CorsAllowsOnlyNecessaryHeadersAndSvgCannotExecuteActiveContent()
    {
        using var host = new ApiHost();
        using var client = host.Client();
        var preflight = new HttpRequestMessage(HttpMethod.Options, "/api/auth/refresh");
        preflight.Headers.Add("Origin", "http://localhost:5173");
        preflight.Headers.Add("Access-Control-Request-Method", "POST");
        preflight.Headers.Add("Access-Control-Request-Headers", "X-FocusUp-Request, X-Unexpected");
        var response = await client.SendAsync(preflight);
        var allowed = string.Join(",", response.Headers.GetValues("Access-Control-Allow-Headers"));
        Assert.Contains("X-FocusUp-Request", allowed, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("X-Unexpected", allowed, StringComparison.OrdinalIgnoreCase);

        var svg = await client.GetAsync("/uploads/badges/first_step.svg");
        Assert.Equal(HttpStatusCode.OK, svg.StatusCode);
        Assert.Equal("image/svg+xml", svg.Content.Headers.ContentType?.MediaType);
        Assert.Contains("sandbox", svg.Headers.GetValues("Content-Security-Policy").Single());
    }

    [Theory]
    [InlineData("Jwt:Secret", "YOUR_JWT_SECRET_THAT_IS_A_PLACEHOLDER")]
    [InlineData("Jwt:Secret", "too-short")]
    [InlineData("Resend:ApiKey", "BEISPIEL_API_PLATZHALTER")]
    [InlineData("Resend:ApiKey", "re_xxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxxx")]
    [InlineData("ConnectionStrings:DefaultConnection", "Data Source=../../Database/YOUR_DATABASE.sqlite")]
    [InlineData("ConnectionStrings:DefaultConnection", "Data Source=:memory:")]
    public void ProductionRejectsExampleOrUnsafeConfiguration(string setting, string value)
    {
        using var host = new ApiHost("Production", new Dictionary<string, string> { [setting] = value });
        var exception = Assert.ThrowsAny<Exception>(() => host.Client());
        Assert.Contains(setting.StartsWith("ConnectionStrings:", StringComparison.Ordinal) ? "DefaultConnection" : setting, exception.ToString());
        Assert.DoesNotContain(value, exception.Message);
    }

    [Fact]
    public async AsyncTask LogoutWithBearerOnlyRevokesActiveFamily()
    {
        using var host = new ApiHost();
        using var client = await host.User("alice");
        (await client.PostAsync("/api/auth/logout", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/auth/me")).StatusCode);
    }

    [Theory]
    [InlineData("register", 20)]
    [InlineData("login", 30)]
    public async AsyncTask RateLimitsCredentialEndpoints(string endpoint, int limit)
    {
        using var host = new ApiHost();
        using var client = host.Client();
        for (int i = 0; i < limit; ++i)
            Assert.Equal(HttpStatusCode.BadRequest, (await client.PostAsJsonAsync("/api/auth/" + endpoint, new { })).StatusCode);
        var throttled = await client.PostAsJsonAsync("/api/auth/" + endpoint, new { });
        Assert.Equal(HttpStatusCode.TooManyRequests, throttled.StatusCode);
        Assert.NotNull(throttled.Headers.RetryAfter);
    }

    [Fact]
    public void PasswordHashDoesNotTruncateLongUnicodePasswords()
    {
        var hasher = new PasswordHasher();
        string prefix = string.Concat(Enumerable.Repeat("ä", 40));
        var hash = hasher.PasswordHashing(prefix + "A");
        Assert.True(hasher.PasswordVerify(prefix + "A", hash));
        Assert.False(hasher.PasswordVerify(prefix + "B", hash));
        Assert.False(hasher.PasswordVerify(prefix + "A", "malformed"));
        Assert.NotEqual(hash, hasher.PasswordHashing(prefix + "A"));
    }

    [Fact]
    public async AsyncTask LegacyPasswordIsUpgradedAtSuccessfulLogin()
    {
        using var host = new ApiHost();
        using var user = await host.User("alice");
        var oldHash = BCrypt.Net.BCrypt.HashPassword("Test-Password123!", 10);
        host.Db.GetConnection();
        host.Db.ExecuteNonQuery("UPDATE User SET password_hash=@hash", "@hash", oldHash);
        await Login(host, "alice");
        host.Db.GetConnection();
        var upgraded = Assert.IsType<string>(host.Db.ExecuteScalar("SELECT password_hash FROM User"));
        var decoded = Convert.FromBase64String(upgraded);
        Assert.Equal(1, decoded[0]); // IdentityV3 format marker.
        Assert.Equal((uint)2, BinaryPrimitives.ReadUInt32BigEndian(decoded.AsSpan(1, 4))); // HMACSHA512.
        Assert.Equal((uint)PasswordHasher.IterationCount, BinaryPrimitives.ReadUInt32BigEndian(decoded.AsSpan(5, 4)));
        Assert.True(new PasswordHasher().PasswordVerify("Test-Password123!", upgraded));
    }

    [Fact]
    public async AsyncTask AccountIdentifierThrottleTreatsKnownAndUnknownAccountsAlike()
    {
        using var host = new ApiHost();
        using var user = await host.User("alice");
        using var client = host.Client();
        foreach (string username in new[] { "alice", "unknown" })
        {
            for (int attempt = 0; attempt < 5; ++attempt)
                Assert.Equal(HttpStatusCode.Forbidden,
                    (await client.PostAsJsonAsync("/api/auth/login", new { usernameOrEmail = username, password = "Wrong-Password123!" })).StatusCode);
            var blocked = await client.PostAsJsonAsync("/api/auth/login", new { usernameOrEmail = username.ToUpperInvariant(), password = "Wrong-Password123!" });
            Assert.Equal(HttpStatusCode.TooManyRequests, blocked.StatusCode);
            Assert.NotNull(blocked.Headers.RetryAfter);
        }
    }

    [Fact]
    public async AsyncTask ForgotPasswordIdentifierLimitIsIndependentOfAccountExistence()
    {
        using var host = new ApiHost();
        using var user = await host.User("alice");
        using var client = host.Client();
        foreach (string email in new[] { "alice@example.test", "unknown@example.test" })
        {
            for (int attempt = 0; attempt < 3; ++attempt)
                (await client.PostAsJsonAsync("/api/auth/forgot-password", new { email })).EnsureSuccessStatusCode();
            Assert.Equal(HttpStatusCode.TooManyRequests,
                (await client.PostAsJsonAsync("/api/auth/forgot-password", new { email = email.ToUpperInvariant() })).StatusCode);
        }
    }

    [Theory]
    [InlineData("/api/stats?rangeInDays=999999999")]
    [InlineData("/api/stats/productivity?from=1900-01-01&to=2026-12-31")]
    [InlineData("/api/dashboard?taskLogLimit=-1")]
    [InlineData("/api/dashboard?taskLogLimit=999999999")]
    public async AsyncTask ResourceIntensiveRequestsAreBounded(string path)
    {
        using var host = new ApiHost();
        using var user = await host.User("alice");
        Assert.Equal(HttpStatusCode.BadRequest, (await user.GetAsync(path)).StatusCode);
    }

    [Fact]
    public async AsyncTask InactiveRefreshSessionCannotContinueEvenBeforeAbsoluteExpiry()
    {
        using var host = new ApiHost();
        using var user = await host.User("alice");
        var login = await Login(host, "alice");
        host.Db.GetConnection();
        host.Db.ExecuteNonQuery("UPDATE UserRefreshToken SET created_at=@old", "@old", DateTime.UtcNow.AddHours(-25));
        using var expired = Session(host, login.Cookie, login.Access);
        Assert.Equal(HttpStatusCode.Unauthorized, (await expired.PostAsync("/api/auth/refresh", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await expired.GetAsync("/api/auth/me")).StatusCode);
    }

    [Fact]
    public async AsyncTask EditingCannotBypassOrRepeatRewardBearingCompletion()
    {
        using var host = new ApiHost();
        using var user = await host.User("alice");
        int id = await ReportingTests.CreateTask(user, "Task");
        var body = new { title = "Task", difficulty = "Easy", durationMin = 10, status = "Completed" };
        Assert.Equal(HttpStatusCode.BadRequest, (await user.PutAsJsonAsync("/api/tasks/" + id, body)).StatusCode);
        (await user.PostAsync($"/api/tasks/{id}/complete", null)).EnsureSuccessStatusCode();
        var reopen = new { body.title, body.difficulty, body.durationMin, status = "Open" };
        Assert.Equal(HttpStatusCode.Conflict, (await user.PutAsJsonAsync("/api/tasks/" + id, reopen)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await user.PostAsync($"/api/tasks/{id}/complete", null)).StatusCode);
        host.Db.GetConnection();
        Assert.Equal(1L, host.Db.ExecuteScalar("SELECT COUNT(*) FROM XPEvent"));
    }

    [Fact]
    public void NativeSqliteIsAboveVulnerableVersions()
    {
        var db = TestDatabaseHelper.Db;
        db.GetConnection();
        var version = Version.Parse(Assert.IsType<string>(db.ExecuteScalar("SELECT sqlite_version()")));
        Assert.True(version >= new Version(3, 50, 2), $"SQLite {version}");
    }

    [Fact]
    public async AsyncTask UnknownNumericEnumAndInvalidColorFailBeforePersistence()
    {
        using var host = new ApiHost();
        using var user = await host.User("alice");
        Assert.Equal(HttpStatusCode.BadRequest, (await user.PostAsJsonAsync("/api/tasks",
            new { title = "Task", difficulty = "999", durationMin = 10 })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await user.PostAsJsonAsync("/api/categories",
            new { name = "Invalid", color = "#zzzzzz" })).StatusCode);
        host.Db.GetConnection();
        Assert.Equal(0L, host.Db.ExecuteScalar("SELECT COUNT(*) FROM Task"));
        Assert.Equal(0L, host.Db.ExecuteScalar("SELECT COUNT(*) FROM Category"));
    }
}
