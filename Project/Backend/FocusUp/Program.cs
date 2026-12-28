using FocusUp.Application.Services;
using FocusUp.Application.Services.Auth;
using FocusUp.Application.Strategies;
using FocusUp.Application.Strategies.Interfaces;
using FocusUp.Infrastructure.Repositories;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using System.IdentityModel.Tokens.Jwt;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using static System.Threading.Tasks.Task;
using System.Text;
using FocusUp.Infrastructure.Data;
using FocusUp.Infrastructure.Health;
using FocusUp.Infrastructure.Backups;
using Microsoft.AspNetCore.StaticFiles;
using FocusUp.Infrastructure.Workers;
using System.Threading.RateLimiting;
using FocusUp.Application.Interfaces;
using Resend;

if (BackupCommand.IsBackupCommand(args))
{
    Environment.ExitCode = BackupCommand.Execute(args);
    return;
}

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 256 * 1024);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? throw new InvalidOperationException("DefaultConnection is required.");

static bool IsPlaceholder(string value) =>
    value.Contains("PLACEHOLDER", StringComparison.OrdinalIgnoreCase)
    || value.Contains("PLATZHALTER", StringComparison.OrdinalIgnoreCase)
    || value.Contains("CHANGE_ME", StringComparison.OrdinalIgnoreCase)
    || value.Contains("CHANGEME", StringComparison.OrdinalIgnoreCase)
    || value.StartsWith("YOUR_", StringComparison.OrdinalIgnoreCase);

var jwtSecret = builder.Configuration["Jwt:Secret"];
var issuer = builder.Configuration["Jwt:Issuer"];
var audience = builder.Configuration["Jwt:Audience"];
if (string.IsNullOrWhiteSpace(jwtSecret) || Encoding.UTF8.GetByteCount(jwtSecret) < 32
    || IsPlaceholder(jwtSecret))
    throw new InvalidOperationException("Jwt:Secret requires at least 32 bytes of cryptographically random material.");
if (string.IsNullOrWhiteSpace(issuer) || string.IsNullOrWhiteSpace(audience))
    throw new InvalidOperationException("Jwt:Issuer and Jwt:Audience are required.");

// The deployment frontend is cross-origin from the API. Only exact declared
// origins receive credentialed CORS and may submit browser cookie operations.
var localEnvironment = builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testing");
var configuredOrigins = builder.Configuration.GetSection("Security:FrontendOrigins").Get<string[]>()
    ?? ["https://www.focusup.ch"];
if (configuredOrigins.Any(value =>
        !Uri.TryCreate(value, UriKind.Absolute, out var uri) ||
        !string.Equals(uri.GetLeftPart(UriPartial.Authority), value, StringComparison.OrdinalIgnoreCase) ||
        !string.IsNullOrEmpty(uri.UserInfo) || value.Contains('*') ||
        (!localEnvironment && uri.IsLoopback) ||
        (uri.Scheme != Uri.UriSchemeHttps &&
            !(localEnvironment && uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback))))
    throw new InvalidOperationException("Security:FrontendOrigins requires exact HTTPS origins (localhost HTTP only in local environments).");
var frontendOrigins = configuredOrigins.AsEnumerable();
if (localEnvironment)
    frontendOrigins = frontendOrigins.Concat(["http://localhost:5173", "http://localhost:4175", "http://localhost:5167"]);
var allowedOrigins = frontendOrigins.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

var resendApiKey = builder.Configuration["Resend:ApiKey"];

if (string.IsNullOrWhiteSpace(resendApiKey))
    throw new InvalidOperationException("Die Konfiguration Resend:ApiKey fehlt.");

if (!localEnvironment && (IsPlaceholder(resendApiKey) ||
    !resendApiKey.StartsWith("re_", StringComparison.Ordinal) ||
    resendApiKey.Length < 16 || resendApiKey[3..].All(c => c is 'x' or 'X')))
    throw new InvalidOperationException("Resend:ApiKey requires a configured production sending key; do not use an example value.");

builder.Services.AddHttpClient<ResendClient>();

builder.Services.Configure<ResendClientOptions>(options =>
{
    options.ApiToken = resendApiKey;
});

builder.Services.AddTransient<IResend, ResendClient>();

var sqliteConfig = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(connectionString);
// Production data belongs in a persistent, explicitly configured database file.
if (!localEnvironment && (string.IsNullOrWhiteSpace(sqliteConfig.DataSource) ||
    IsPlaceholder(sqliteConfig.DataSource) ||
    sqliteConfig.DataSource.Contains("YOUR_DATABASE", StringComparison.OrdinalIgnoreCase) ||
    sqliteConfig.DataSource == ":memory:" ||
    sqliteConfig.Mode == Microsoft.Data.Sqlite.SqliteOpenMode.Memory ||
    !Path.IsPathFullyQualified(sqliteConfig.DataSource)))
    throw new InvalidOperationException("Production DefaultConnection must point to a persistent absolute SQLite file.");

builder.AddFocusUpBackups(connectionString);

var databaseConnection = DatabaseConnection.GetInstance(connectionString);

if (!string.IsNullOrWhiteSpace(sqliteConfig.DataSource)
    && sqliteConfig.DataSource != ":memory:"
    && sqliteConfig.Mode != Microsoft.Data.Sqlite.SqliteOpenMode.Memory)
{
    var directory = Path.GetDirectoryName(
        Path.GetFullPath(sqliteConfig.DataSource)
    );

    if (directory is not null)
        Directory.CreateDirectory(directory);
}

new DatabaseMigrationRunner(databaseConnection).Run();
var readiness = new DeploymentReadiness(connectionString,
    Path.Combine(Directory.GetCurrentDirectory(), "database", "migrations"),
    Path.Combine(AppContext.BaseDirectory, "release.json"));

builder.Services.AddSingleton(databaseConnection);
builder.Services.AddSingleton<PasswordHasher>();
builder.Services.AddSingleton<AuthRequestThrottle>();
builder.Services.AddSingleton<JwtTokenService>();

builder.Services.AddEndpointsApiExplorer();

const string schemeId = "Bearer";
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "FocusUp API",
        Version = "v1"
    });

    options.AddSecurityDefinition(schemeId, new OpenApiSecurityScheme
    {
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Name = "Authorization",
        Description = "JWT Authorization header using the Bearer scheme."
    });

    options.AddSecurityRequirement(_ => new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecuritySchemeReference(schemeId),
            new List<string>()
        }
    });
});


builder.Services.AddCors(options =>
{
    options.AddPolicy("Frontend", polity =>
    {
        polity.WithOrigins(allowedOrigins)
            .WithHeaders("Content-Type", "Authorization", "X-FocusUp-Request")
            .WithMethods("GET", "HEAD", "POST", "PUT", "DELETE", "PATCH");
        polity.AllowCredentials();
    });
});

builder.Services.AddControllers();

builder.Services.AddScoped<BadgeService>();
builder.Services.AddScoped<LevelService>();
builder.Services.AddScoped<StreakService>();
builder.Services.AddScoped<TaskCompletionService>();
builder.Services.AddScoped<TaskService>();
builder.Services.AddScoped<XPService>();
builder.Services.AddScoped<AuthService>();
builder.Services.AddScoped<StatsService>();
builder.Services.AddScoped<CategoryService>();
builder.Services.AddScoped<TaskLogService>();
builder.Services.AddScoped<UserService>();
builder.Services.AddScoped<UserStatsService>();
builder.Services.AddScoped<XpEventService>();

builder.Services.AddScoped<IStreakRuleStrategy, DefaultStreakRuleStrategy>();
builder.Services.AddScoped<IXpCalculationStrategy, DefaultXpCalculationStrategy>();
builder.Services.AddScoped<ILevelStrategy, QuadraticLevelStrategy>();
builder.Services.AddScoped<IBadgeRule, StreakBadgeRule>();
builder.Services.AddScoped<IBadgeRule, TasksCompletedBadgeRule>();
builder.Services.AddScoped<IBadgeRule, TimeLoggedBadgeRule>();
builder.Services.AddScoped<IBadgeRule, TotalXpBadgeRule>();
builder.Services.AddScoped<IBadgeRule, ComebackAfterBreakBadgeRule>();
builder.Services.AddScoped<IBadgeRule, ConsistencyDeadlineBadgeRule>();
builder.Services.AddScoped<IBadgeRule, ConsistencyEveningBadgeRule>();
builder.Services.AddScoped<IBadgeRule, ConsistencyMorningBadgeRule>();
builder.Services.AddScoped<IBadgeRule, DifficultyEasyBadgeRule>();
builder.Services.AddScoped<IBadgeRule, DifficultyHardBadgeRule>();
builder.Services.AddScoped<IBadgeRule, DifficultyHardcoreBadgeRule>();
builder.Services.AddScoped<IBadgeRule, LongTaskDurationBadgeRule>();
builder.Services.AddScoped<IBadgeRule, TasksCompletedSingleDayBadgeRule>();

builder.Services.AddScoped<BadgeRepository>();
builder.Services.AddScoped<TaskLogRepository>();
builder.Services.AddScoped<TaskRepository>();
builder.Services.AddScoped<UserBadgeRepository>();
builder.Services.AddScoped<UserRepository>();
builder.Services.AddScoped<UserStatsRepository>();
builder.Services.AddScoped<XPEventRepository>();
builder.Services.AddScoped<CategoryRepository>();
builder.Services.AddScoped<UserRefreshTokenRepository>();

builder.Services.AddScoped<IEmailService, EmailService>();

builder.Services.AddScoped<PasswordResetTokenRepository>();
builder.Services.AddScoped<PasswordResetService>();
builder.Services.AddSingleton<PasswordResetQueue>();
builder.Services.AddHostedService<PasswordResetWorkers>();

// IP-based safeguards intentionally use the actual connection address, not an
// arbitrary forwarded header. Multi-instance deployments additionally need an edge limit.
static RateLimitPartition<string> IpWindow(HttpContext context, int permits) =>
    RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
        _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = permits,
            Window = TimeSpan.FromMinutes(1),
            QueueLimit = 0,
            AutoReplenishment = true,
        });

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
        context.Request.Path.StartsWithSegments("/api")
            ? IpWindow(context, 600)
            : RateLimitPartition.GetNoLimiter("non-api"));
    options.AddPolicy("login", context => IpWindow(context, 30));
    options.AddPolicy("registration", context => IpWindow(context, 20));
    options.AddPolicy("refresh", context => IpWindow(context, 60));
    options.AddPolicy("password-forgot", context => IpWindow(context, 10));
    options.AddPolicy("password-reset", context => IpWindow(context, 10));
    options.OnRejected = (context, _) =>
    {
        if (context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var retryAfter))
            context.HttpContext.Response.Headers.RetryAfter = Math.Ceiling(retryAfter.TotalSeconds).ToString(System.Globalization.CultureInfo.InvariantCulture);
        return ValueTask.CompletedTask;
    };
});

var key = Encoding.UTF8.GetBytes(jwtSecret);

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.IncludeErrorDetails = false;

        options.MapInboundClaims = false;

        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = issuer,
            ValidAudience = audience,
            RequireExpirationTime = true,
            RequireSignedTokens = true,
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ClockSkew = TimeSpan.FromSeconds(30),
            IssuerSigningKey = new SymmetricSecurityKey(key)
        };
        options.Events = new JwtBearerEvents
        {
            OnTokenValidated = context =>
            {
                // A valid signature alone is insufficient: logout, account deletion
                // and password reset must disable an already issued access token.
                var sid = context.Principal?.FindFirst("sid")?.Value;
                var subject = context.Principal?.FindFirst(JwtRegisteredClaimNames.Sub)?.Value;
                if (!Guid.TryParseExact(sid, "N", out _) ||
                    !int.TryParse(subject, out int userId) || userId <= 0 ||
                    !context.HttpContext.RequestServices.GetRequiredService<UserRefreshTokenRepository>()
                        .IsActiveForUser(sid!, userId))
                    context.Fail("Inactive session.");
                return System.Threading.Tasks.Task.CompletedTask;
            }
        };
    });

// New API routes are authenticated unless explicitly marked AllowAnonymous.
builder.Services.AddAuthorization(options =>
    options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
var app = builder.Build();

// Railway terminates TLS at its edge. Do not trust user-supplied forwarded
// headers or redirect the internal HTTP hop; publish HSTS on production replies.
app.Use(async (context, next) =>
{
    context.Response.OnStarting(() =>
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
    });

    // SameSite=None is needed for the hosted frontend. CORS alone does not
    // prevent a browser from sending a simple cross-origin state-changing POST.
    // Require the trusted frontend Origin when a browser supplies it.
    var browserRequest = context.Request.Headers.ContainsKey("Origin") ||
        context.Request.Headers.ContainsKey("Sec-Fetch-Site");
    var authPath = context.Request.Path.Value?.TrimEnd('/');
    bool cookieMutation = string.Equals(authPath, "/api/auth/login", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(authPath, "/api/auth/refresh", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(authPath, "/api/auth/logout", StringComparison.OrdinalIgnoreCase);
    if (HttpMethods.IsPost(context.Request.Method) && context.Request.Path.StartsWithSegments("/api/auth") &&
        ((context.Request.Headers.TryGetValue("Origin", out var origin)
            ? origin.Count != 1 || !allowedOrigins.Contains(origin[0], StringComparer.OrdinalIgnoreCase)
            : context.Request.Headers["Sec-Fetch-Site"] == "cross-site") ||
        (cookieMutation && browserRequest && context.Request.Headers["X-FocusUp-Request"] != "1")))
    {
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return;
    }
    await next();
});
if (!localEnvironment)
    app.UseExceptionHandler(new ExceptionHandlerOptions
    {
        ExceptionHandler = async context =>
            await Results.Problem(title: "An unexpected error has occurred.", statusCode: 500).ExecuteAsync(context)
    });

app.UseRouting();
app.UseCors("Frontend");
app.UseStaticFiles();

if (localEnvironment)
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapGet("/health", readiness.Check).AllowAnonymous();


var port = Environment.GetEnvironmentVariable("PORT") ?? "8080";
app.Urls.Add($"http://0.0.0.0:{port}");


app.Run();
