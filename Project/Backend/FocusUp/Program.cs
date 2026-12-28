using FocusUp.Application.Services;
using FocusUp.Application.Startup;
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

var (jwtSecret, issuer, audience) = StartupSecurity.GetJwtSettings(builder.Configuration);
var localEnvironment = builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testing");
var allowedOrigins = StartupSecurity.GetAllowedOrigins(builder.Configuration, localEnvironment);
var resendApiKey = StartupSecurity.GetResendKey(builder.Configuration, localEnvironment);

builder.Services.AddHttpClient<ResendClient>();

builder.Services.Configure<ResendClientOptions>(options =>
{
    options.ApiToken = resendApiKey;
});

builder.Services.AddTransient<IResend, ResendClient>();

var sqliteConfig = StartupSecurity.GetSqliteSettings(connectionString, localEnvironment);
builder.AddFocusUpBackups(connectionString);

var databaseConnection = DatabaseConnection.GetInstance(connectionString);
StartupSecurity.CreateDatabaseDirectory(sqliteConfig);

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
            OnTokenValidated = StartupSecurity.ValidateSession
        };
    });

// New API routes are authenticated unless explicitly marked AllowAnonymous.
builder.Services.AddAuthorization(options =>
    options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());
var app = builder.Build();

// Railway terminates TLS at its edge; the internal HTTP hop remains private.
app.Use(async (context, next) =>
{
    context.Response.OnStarting(() => StartupSecurity.AddSecurityHeaders(context, localEnvironment));
    if (StartupSecurity.RejectAuthRequest(context.Request, allowedOrigins))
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


await app.RunAsync();
