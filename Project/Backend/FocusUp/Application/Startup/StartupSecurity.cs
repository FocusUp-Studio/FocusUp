using FocusUp.Infrastructure.Repositories;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Data.Sqlite;
using System.IdentityModel.Tokens.Jwt;
using System.Text;

namespace FocusUp.Application.Startup;

internal static class StartupSecurity
{
    private static bool IsPlaceholder(string value) =>
        value.Contains("PLACEHOLDER", StringComparison.OrdinalIgnoreCase)
        || value.Contains("PLATZHALTER", StringComparison.OrdinalIgnoreCase)
        || value.Contains("CHANGE_ME", StringComparison.OrdinalIgnoreCase)
        || value.Contains("CHANGEME", StringComparison.OrdinalIgnoreCase)
        || value.StartsWith("YOUR_", StringComparison.OrdinalIgnoreCase);

    internal static (string Secret, string Issuer, string Audience) GetJwtSettings(IConfiguration configuration)
    {
        var secret = configuration["Jwt:Secret"];
        var issuer = configuration["Jwt:Issuer"];
        var audience = configuration["Jwt:Audience"];
        if (string.IsNullOrWhiteSpace(secret) || Encoding.UTF8.GetByteCount(secret) < 32 || IsPlaceholder(secret))
            throw new InvalidOperationException("Jwt:Secret requires at least 32 bytes of cryptographically random material.");
        if (string.IsNullOrWhiteSpace(issuer) || string.IsNullOrWhiteSpace(audience))
            throw new InvalidOperationException("Jwt:Issuer and Jwt:Audience are required.");
        return (secret, issuer, audience);
    }

    // Only exact declared origins receive credentialed CORS and may submit browser cookie operations.
    internal static string[] GetAllowedOrigins(IConfiguration configuration, bool localEnvironment)
    {
        var configuredOrigins = configuration.GetSection("Security:FrontendOrigins").Get<string[]>()
            ?? ["https://www.focusup.ch"];
        if (configuredOrigins.Any(value => !IsValidOrigin(value, localEnvironment)))
            throw new InvalidOperationException("Security:FrontendOrigins requires exact HTTPS origins (localhost HTTP only in local environments).");

        var frontendOrigins = configuredOrigins.AsEnumerable();
        if (localEnvironment)
            frontendOrigins = frontendOrigins.Concat(["http://localhost:5173", "http://localhost:4175", "http://localhost:5167"]);
        return frontendOrigins.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static bool IsValidOrigin(string value, bool localEnvironment)
    {
        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
            !string.Equals(uri.GetLeftPart(UriPartial.Authority), value, StringComparison.OrdinalIgnoreCase) ||
            !string.IsNullOrEmpty(uri.UserInfo) || value.Contains('*'))
            return false;
        if (!localEnvironment && uri.IsLoopback)
            return false;
        return uri.Scheme == Uri.UriSchemeHttps || (localEnvironment && uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback);
    }

    internal static string GetResendKey(IConfiguration configuration, bool localEnvironment)
    {
        var key = configuration["Resend:ApiKey"];
        if (string.IsNullOrWhiteSpace(key))
            throw new InvalidOperationException("Die Konfiguration Resend:ApiKey fehlt.");
        if (!localEnvironment && (IsPlaceholder(key) || !key.StartsWith("re_", StringComparison.Ordinal) ||
            key.Length < 16 || key[3..].All(c => c is 'x' or 'X')))
            throw new InvalidOperationException("Resend:ApiKey requires a configured production sending key; do not use an example value.");
        return key;
    }

    internal static SqliteConnectionStringBuilder GetSqliteSettings(string connectionString, bool localEnvironment)
    {
        var config = new SqliteConnectionStringBuilder(connectionString);
        // Production data belongs in a persistent, explicitly configured database file.
        if (!localEnvironment && (string.IsNullOrWhiteSpace(config.DataSource) ||
            IsPlaceholder(config.DataSource) || config.DataSource.Contains("YOUR_DATABASE", StringComparison.OrdinalIgnoreCase) ||
            config.DataSource == ":memory:" || config.Mode == SqliteOpenMode.Memory || !Path.IsPathFullyQualified(config.DataSource)))
            throw new InvalidOperationException("Production DefaultConnection must point to a persistent absolute SQLite file.");
        return config;
    }

    internal static void CreateDatabaseDirectory(SqliteConnectionStringBuilder config)
    {
        if (string.IsNullOrWhiteSpace(config.DataSource) || config.DataSource == ":memory:" || config.Mode == SqliteOpenMode.Memory)
            return;
        var directory = Path.GetDirectoryName(Path.GetFullPath(config.DataSource));
        if (directory is not null)
            Directory.CreateDirectory(directory);
    }

    internal static System.Threading.Tasks.Task ValidateSession(TokenValidatedContext context)
    {
        // A valid signature alone is insufficient: logout, account deletion and password reset must disable issued access tokens.
        var sid = context.Principal?.FindFirst("sid")?.Value;
        var subject = context.Principal?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
        if (!Guid.TryParseExact(sid, "N", out _) || !int.TryParse(subject, out int userId) || userId <= 0 ||
            !context.HttpContext.RequestServices.GetRequiredService<UserRefreshTokenRepository>().IsActiveForUser(sid!, userId))
            context.Fail("Inactive session.");
        return System.Threading.Tasks.Task.CompletedTask;
    }

    internal static System.Threading.Tasks.Task AddSecurityHeaders(HttpContext context, bool localEnvironment)
    {
        var headers = context.Response.Headers;
        headers["X-Content-Type-Options"] = "nosniff";
        headers["X-Frame-Options"] = "DENY";
        headers["Referrer-Policy"] = "no-referrer";
        headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
        if (!localEnvironment)
            headers["Strict-Transport-Security"] = "max-age=31536000; includeSubDomains";
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            headers["Cache-Control"] = "no-store";
            headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'; base-uri 'none'";
        }
        else if (context.Request.Path.StartsWithSegments("/uploads/badges") &&
            string.Equals(Path.GetExtension(context.Request.Path.Value), ".svg", StringComparison.OrdinalIgnoreCase))
        {
            headers["Content-Security-Policy"] = "default-src 'none'; sandbox; frame-ancestors 'none'";
        }
        return System.Threading.Tasks.Task.CompletedTask;
    }

    // SameSite=None is needed for the hosted frontend; CORS alone doesn't prevent simple cross-origin state-changing POSTs.
    internal static bool RejectAuthRequest(HttpRequest request, string[] allowedOrigins)
    {
        if (!HttpMethods.IsPost(request.Method) || !request.Path.StartsWithSegments("/api/auth"))
            return false;
        if (HasUntrustedOrigin(request, allowedOrigins))
            return true;
        var browserRequest = request.Headers.ContainsKey("Origin") || request.Headers.ContainsKey("Sec-Fetch-Site");
        return IsCookieMutation(request.Path.Value?.TrimEnd('/')) && browserRequest && request.Headers["X-FocusUp-Request"] != "1";
    }

    private static bool HasUntrustedOrigin(HttpRequest request, string[] allowedOrigins) =>
        request.Headers.TryGetValue("Origin", out var origin)
            ? origin.Count != 1 || !allowedOrigins.Contains(origin[0], StringComparer.OrdinalIgnoreCase)
            : request.Headers["Sec-Fetch-Site"] == "cross-site";

    private static bool IsCookieMutation(string? path) =>
        string.Equals(path, "/api/auth/login", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(path, "/api/auth/refresh", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(path, "/api/auth/logout", StringComparison.OrdinalIgnoreCase);
}
