using System.Net;
using System.Net.Http.Json;
using System.Text.RegularExpressions;
using FocusUp.Application.Services;
using FocusUp.Application.Services.Auth;
using Microsoft.Extensions.DependencyInjection;
using AsyncTask = System.Threading.Tasks.Task;

namespace FocusUp.Tests.Http;

public class PasswordResetTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async AsyncTask WorkerDeliversSingleUseLinkAndEnforcesExpiry(bool expired)
    {
        using var host = new ApiHost();
        using var user = await host.User("alice");
        async System.Threading.Tasks.Task<string> Request(string email)
        {
            var result = await user.PostAsJsonAsync("/api/auth/forgot-password", new { email });
            result.EnsureSuccessStatusCode();
            return await result.Content.ReadAsStringAsync();
        }
        Assert.Equal(await Request("missing@example.test"), await Request("alice@example.test"));
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var mail = await host.Mail.Sent.Reader.ReadAsync(timeout.Token);
        Assert.Equal("alice@example.test", mail.Recipient);
        var match = Regex.Match(mail.Body, @"[#]token=([A-Fa-f0-9]+)");
        Assert.True(match.Success);
        if (expired)
        {
            host.Db.GetConnection();
            host.Db.ExecuteNonQuery("UPDATE PasswordResetToken SET expires_at='2000-01-01'");
        }
        var body = new { token = match.Groups[1].Value, newPassword = "Changed-12345!" };
        var result = await user.PostAsJsonAsync("/api/auth/reset-password", body);
        Assert.Equal(expired ? HttpStatusCode.BadRequest : HttpStatusCode.OK, result.StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await user.PostAsJsonAsync("/api/auth/reset-password", body)).StatusCode);
        var login = await user.PostAsJsonAsync("/api/auth/login", new { usernameOrEmail = "alice", password = body.newPassword });
        Assert.Equal(expired ? HttpStatusCode.Forbidden : HttpStatusCode.OK, login.StatusCode);
    }

    [Fact]
    public async AsyncTask WorkerContinuesAfterDeliveryFailure()
    {
        using var host = new ApiHost();
        using var first = await host.User("first");
        using var next = await host.User("next");
        host.Mail.FailingRecipient = "first@example.test";
        foreach (var email in new[] { "first@example.test", "next@example.test" })
            (await next.PostAsJsonAsync("/api/auth/forgot-password", new { email })).EnsureSuccessStatusCode();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        Assert.Equal("next@example.test", (await host.Mail.Sent.Reader.ReadAsync(timeout.Token)).Recipient);
    }

    [Fact]
    public async AsyncTask ResetLimitRejectsEleventhRequest()
    {
        using var host = new ApiHost();
        using var client = host.Client();
        for (int i = 0; i < 10; i++)
            (await client.PostAsJsonAsync("/api/auth/forgot-password", new { email = $"unknown{i}@example.test" })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.TooManyRequests,
            (await client.PostAsJsonAsync("/api/auth/forgot-password", new { email = "unknown@example.test" })).StatusCode);
    }

    [Fact]
    public void FullQueueReturnsServiceUnavailable()
    {
        var queue = new PasswordResetQueue();
        for (int i = 0; i < 256; i++) Assert.True(queue.TryEnqueue("test@example.test"));
        var service = new PasswordResetService(null!, null!, null!, queue, null!);
        var controller = new FocusUp.Controllers.AuthController(null!, null!, null!, service, new AuthRequestThrottle());
        var result = controller.ForgotPassword(new() { Email = "another@example.test" });
        Assert.Equal(503, Assert.IsType<Microsoft.AspNetCore.Mvc.ObjectResult>(result).StatusCode);
    }
}
