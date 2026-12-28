using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading.Channels;
using FocusUp.Application.Interfaces;
using FocusUp.Controllers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using AsyncTask = System.Threading.Tasks.Task;

namespace FocusUp.Tests.Http;

public sealed class TestMailbox : IEmailService
{
    public Channel<(string Recipient, string Body)> Sent { get; } = Channel.CreateUnbounded<(string, string)>();
    public string? FailingRecipient { get; set; }
    public AsyncTask SendEmailAsync(string recipient, string subject, string text)
    {
        if (recipient == FailingRecipient) throw new InvalidOperationException("Simulated delivery failure");
        Sent.Writer.TryWrite((recipient, text));
        return AsyncTask.CompletedTask;
    }
}

public sealed class ApiHost(string environment = "Development", IReadOnlyDictionary<string, string>? overrides = null) : WebApplicationFactory<AuthController>
{
    public TestMailbox Mail { get; } = new();
    public DatabaseConnection Db { get; } = TestDatabaseHelper.Db;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        builder.UseSetting("ConnectionStrings:DefaultConnection", TestDatabaseHelper.ConnectionString);
        // Generate unused production-shaped values; the test mailbox never sends externally.
        builder.UseSetting("Resend:ApiKey", "re_" + Convert.ToHexString(RandomNumberGenerator.GetBytes(32)));
        builder.UseSetting("Jwt:Secret", environment == "Production"
            ? Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            : "focusup-integration-tests-only-0123456789abcdef");
        builder.UseSetting("Jwt:Audience", "test-client");
        builder.UseSetting("Jwt:Issuer", "focusup-tests");
        if (overrides != null)
            foreach (var (key, value) in overrides)
                builder.UseSetting(key, value);
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IEmailService>();
            services.AddSingleton<IEmailService>(Mail);
        });
    }

    public HttpClient Client()
    {
        // Program reads migration scripts relative to the current directory at startup.
        var previous = Environment.CurrentDirectory;
        try
        {
            Environment.CurrentDirectory = AppContext.BaseDirectory;
            return CreateClient(new WebApplicationFactoryClientOptions
            {
                BaseAddress = new Uri("https://localhost"),
                HandleCookies = false
            });
        }
        finally { Environment.CurrentDirectory = previous; }
    }

    public async System.Threading.Tasks.Task<HttpClient> User(string username)
    {
        var client = Client();
        var registration = await client.PostAsJsonAsync("/api/auth/register",
            new { username, email = username + "@example.test", password = "Test-Password123!" });
        registration.EnsureSuccessStatusCode();
        var login = await client.PostAsJsonAsync("/api/auth/login",
            new { usernameOrEmail = username, password = "Test-Password123!" });
        login.EnsureSuccessStatusCode();
        var json = await login.Content.ReadFromJsonAsync<JsonElement>();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", json.GetProperty("token").GetString());
        return client;
    }
}
