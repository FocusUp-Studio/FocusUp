using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FocusUp.Application.Interfaces;
using FocusUp.Controllers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

var directory = Environment.GetEnvironmentVariable("FOCUSUP_E2E_DIR")
    ?? throw new InvalidOperationException("FOCUSUP_E2E_DIR must identify a temporary test directory.");
Directory.CreateDirectory(directory);
Directory.SetCurrentDirectory(AppContext.BaseDirectory);
using var factory = new E2eFactory(directory);
factory.UseKestrel(options => options.ListenLocalhost(5167));
using var client = factory.CreateClient();
Console.WriteLine("FocusUp E2E backend ready at http://localhost:5167");
await System.Threading.Tasks.Task.Delay(Timeout.Infinite);

sealed class E2eFactory(string directory) : WebApplicationFactory<AuthController>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:DefaultConnection",
            $"Data Source={Path.Combine(directory, "focusup-e2e.db")};Foreign Keys=True;Pooling=False");
        builder.UseSetting("Resend:ApiKey", "test-only-no-external-delivery");
        builder.UseSetting("Jwt:Secret", "local-e2e-test-secret-0123456789-abcdef0123456789");
        builder.UseSetting("Jwt:Issuer", "focusup-e2e");
        builder.UseSetting("Jwt:Audience", "focusup-browser");
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IEmailService>();
            services.AddSingleton<IEmailService>(new FileMailbox(directory));
        });
    }
}

sealed class FileMailbox(string directory) : IEmailService
{
    public static string Filename(string recipient) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(recipient))) + ".json";

    public async System.Threading.Tasks.Task SendEmailAsync(string recipient, string subject, string text)
    {
        var folder = Path.Combine(directory, "mail");
        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, Filename(recipient));
        var pending = path + ".pending";
        await File.WriteAllTextAsync(pending, JsonSerializer.Serialize(new { recipient, subject, text }));
        File.Move(pending, path, overwrite: true);
    }
}
