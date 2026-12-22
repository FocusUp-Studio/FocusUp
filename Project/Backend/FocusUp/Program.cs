using FocusUp.Application.Services;
using FocusUp.Application.Services.Auth;
using FocusUp.Application.Strategies;
using FocusUp.Application.Strategies.Interfaces;
using FocusUp.Infrastructure.Repositories;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using static System.Threading.Tasks.Task;
using System.Text;
using FocusUp.Infrastructure.Data;
using Microsoft.AspNetCore.StaticFiles;
using FocusUp.Infrastructure.Workers;
using System.Threading.RateLimiting;
using FocusUp.Application.Interfaces;
using Resend;

var builder = WebApplication.CreateBuilder(args);

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")!;

var resendApiKey = builder.Configuration["Resend:ApiKey"];

if (string.IsNullOrEmpty(resendApiKey))
{
    throw new InvalidOperationException("Die Konfiguration Resend:ApiKey fehlt.");
}

builder.Services.AddHttpClient<ResendClient>();

builder.Services.Configure<ResendClientOptions>(options =>
{
    options.ApiToken = resendApiKey;
});

builder.Services.AddTransient<IResend, ResendClient>();

var databaseConnection = DatabaseConnection.GetInstance(connectionString);


var sqliteConfig = new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(connectionString);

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

builder.Services.AddSingleton(databaseConnection);
builder.Services.AddSingleton<PasswordHasher>();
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
        polity.WithOrigins("http://localhost:5173", "https://www.focusup.ch").AllowAnyHeader().AllowAnyMethod();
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

builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("password-reset", context =>
        RateLimitPartition.GetFixedWindowLimiter(
                context.Connection.RemoteIpAddress?.ToString() ?? "unknown",
                _ => new FixedWindowRateLimiterOptions
                {
                    PermitLimit = 10,
                    Window = TimeSpan.FromMinutes(1),
                    QueueLimit = 0,
                    AutoReplenishment = true,
                }
            )
    );
});

var key = Encoding.UTF8.GetBytes(builder.Configuration["Jwt:Secret"]!);

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.IncludeErrorDetails = true;

        options.MapInboundClaims = false;

        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"],
            ValidAudience = builder.Configuration["Jwt:Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(key)
        };
    });

builder.Services.AddAuthorization();
var app = builder.Build();

//app.UseHttpsRedirection();

app.UseCors("Frontend");

app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        ctx.Context.Response.Headers["Access-Control-Allow-Origin"] = "https://www.focusup.ch";
        ctx.Context.Response.Headers["Access-Control-Allow-Credentials"] = "true";
    }
});

app.UseSwagger();
app.UseSwaggerUI();

app.UseAuthentication();
app.UseAuthorization();

app.UseRateLimiter();

app.MapControllers();


var port = Environment.GetEnvironmentVariable("PORT") ?? "8080";
app.Urls.Add($"http://0.0.0.0:{port}");


app.Run();
