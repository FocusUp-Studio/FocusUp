using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using AsyncTask = System.Threading.Tasks.Task;

namespace FocusUp.Tests.Http;

public class ApiTests
{
    [Theory]
    [InlineData("tasks")]
    [InlineData("stats")]
    [InlineData("dashboard")]
    [InlineData("badges")]
    [InlineData("categories")]
    [InlineData("auth/me")]
    public async AsyncTask ProtectedRoutesRequireLogin(string route)
    {
        using var host = new ApiHost();
        using var client = host.Client();
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/" + route)).StatusCode);
    }

    [Fact]
    public async AsyncTask AccountLifecycleChecksIdentityRotationAndDeletion()
    {
        using var host = new ApiHost();
        using var user = await host.User("alice");
        const string email = "alice@example.test";
        var me = await user.GetFromJsonAsync<JsonElement>("/api/auth/me");
        Assert.Equal(email, me.GetProperty("email").GetString());
        foreach (var data in new[] { new { username = "bob", email }, new { username = "alice", email = "bob@example.test" } })
            Assert.Equal(HttpStatusCode.Conflict, (await user.PostAsJsonAsync("/api/auth/register",
                new { data.username, data.email, password = "AnotherPassword1!" })).StatusCode);

        var wrong = await user.PostAsJsonAsync("/api/auth/login", new { usernameOrEmail = email, password = "wrong" });
        Assert.Equal(HttpStatusCode.Forbidden, wrong.StatusCode);
        var login = await user.PostAsJsonAsync("/api/auth/login", new { usernameOrEmail = email, password = "Test-Password123!" });
        login.EnsureSuccessStatusCode();
        var header = login.Headers.GetValues("Set-Cookie").Single();
        Assert.StartsWith("__Host-focusup-refresh=", header);
        Assert.Contains("path=/", header.ToLowerInvariant());
        Assert.DoesNotContain("domain=", header.ToLowerInvariant());
        Assert.Contains("httponly", header.ToLowerInvariant());
        Assert.Contains("secure", header.ToLowerInvariant());
        Assert.Contains("samesite=none", header.ToLowerInvariant());
        using var session = host.Client();
        session.DefaultRequestHeaders.Add("Cookie", header.Split(';')[0]);
        var rotated = await session.PostAsync("/api/auth/refresh", null);
        rotated.EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await session.PostAsync("/api/auth/refresh", null)).StatusCode);
        session.DefaultRequestHeaders.Remove("Cookie");
        session.DefaultRequestHeaders.Add("Cookie", rotated.Headers.GetValues("Set-Cookie").Single().Split(';')[0]);
        (await session.PostAsync("/api/auth/logout", null)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.Unauthorized, (await session.PostAsync("/api/auth/refresh", null)).StatusCode);
        Assert.Equal(1L, host.Db.ExecuteScalar("SELECT COUNT(*) FROM UserStats"));
        (await user.DeleteAsync("/api/auth/me")).EnsureSuccessStatusCode();
        foreach (var table in new[] { "User", "UserStats", "UserRefreshToken" })
            Assert.Equal(0L, host.Db.ExecuteScalar("SELECT COUNT(*) FROM " + table));
    }

    [Fact]
    public async AsyncTask CategoryAndTaskCrudPreservesOwnership()
    {
        using var host = new ApiHost();
        using var owner = await host.User("owner");
        using var other = await host.User("other");
        var category = new { name = "Lernen", color = "#123456" };
        var created = await owner.PostAsJsonAsync("/api/categories", category);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        int categoryId = await created.Content.ReadFromJsonAsync<int>();
        string url = $"/api/categories/{categoryId}";
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync("/api/categories", category)).StatusCode);
        Assert.Empty(await other.GetFromJsonAsync<JsonElement[]>("/api/categories") ?? throw new InvalidOperationException());
        Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.PutAsJsonAsync(url, category)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.DeleteAsync(url)).StatusCode);
        (await owner.PutAsJsonAsync(url, new { name = "Arbeit", category.color })).EnsureSuccessStatusCode();
        Assert.Equal("Arbeit", (await owner.GetFromJsonAsync<JsonElement>(url)).GetProperty("name").GetString());
        var task = new { title = "Mathe", description = "", difficulty = "Easy", durationMin = 30, categoryId, status = "Open" };
        var result = await owner.PostAsJsonAsync("/api/tasks", task);
        Assert.Equal(HttpStatusCode.Created, result.StatusCode);
        string taskUrl = "/api/tasks/" + await result.Content.ReadFromJsonAsync<int>();
        Assert.Equal(HttpStatusCode.Forbidden, (await other.PutAsJsonAsync(taskUrl, task)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await other.DeleteAsync(taskUrl)).StatusCode);
        (await owner.PutAsJsonAsync(taskUrl, task)).EnsureSuccessStatusCode();
        (await owner.DeleteAsync(url)).EnsureSuccessStatusCode();
        var list = await owner.GetFromJsonAsync<JsonElement[]>("/api/tasks");
        Assert.Equal(JsonValueKind.Null, Assert.Single(list!).GetProperty("categoryId").ValueKind);
        (await owner.DeleteAsync(taskUrl)).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync(taskUrl)).StatusCode);
    }

    [Theory]
    [InlineData("", 5, "Easy")]
    [InlineData("Task", -1, "Hard")]
    [InlineData("Task", 5, "invalid")]
    public async AsyncTask InvalidTaskDoesNotPersist(string title, int minutes, string difficulty)
    {
        using var host = new ApiHost();
        using var client = await host.User("user");
        var result = await client.PostAsJsonAsync("/api/tasks", new { title, durationMin = minutes, difficulty });
        Assert.Equal(HttpStatusCode.BadRequest, result.StatusCode);
        Assert.Equal(0L, host.Db.ExecuteScalar("SELECT COUNT(*) FROM Task"));
    }
}
