using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using HeroStory.Api.Middleware;
using HeroStory.Api.Services;
using HeroStory.Core.Entities;
using HeroStory.Infrastructure.Clients;
using HeroStory.Infrastructure.Data;
using HeroStory.Infrastructure.Storage;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);

builder.Configuration.AddEnvironmentVariables();

builder.Services.AddControllers().AddJsonOptions(options =>
{
    options.JsonSerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
});
builder.Services.AddEndpointsApiExplorer();
if (builder.Environment.IsDevelopment())
{
    builder.Services.AddSwaggerGen();
}
builder.Services.AddHttpContextAccessor();

var connectionString = SqlConnectionStringResolver.Resolve(builder.Configuration);
if (string.IsNullOrWhiteSpace(connectionString) && !builder.Environment.IsDevelopment())
{
    throw new InvalidOperationException(
        "A relational database connection or AZURE_SQL_SERVER_FQDN/AZURE_SQL_DATABASE_NAME is required in Production.");
}

builder.Services.AddDbContext<AppDbContext>(options =>
    _ = string.IsNullOrWhiteSpace(connectionString)
        ? options.UseInMemoryDatabase("hero-story")
        : options.UseSqlServer(connectionString));
builder.Services
    .AddIdentityCore<ApplicationUser>(options =>
    {
        options.Password.RequireDigit = true;
        options.Password.RequiredLength = 6;
        options.Password.RequireUppercase = false;
        options.Password.RequireLowercase = false;
        options.Password.RequireNonAlphanumeric = false;
        options.User.RequireUniqueEmail = true;
    })
    .AddRoles<IdentityRole<Guid>>()
    .AddEntityFrameworkStores<AppDbContext>()
    .AddSignInManager();

var jwtSecret = builder.Configuration["JWT_SECRET"];
if (string.IsNullOrWhiteSpace(jwtSecret))
{
    if (builder.Environment.IsDevelopment())
    {
        jwtSecret = "12345678901234567890123456789012";
    }
    else
    {
        throw new InvalidOperationException("JWT_SECRET is required.");
    }
}
var jwtIssuer = builder.Configuration["JWT_ISSUER"];
var jwtAudience = builder.Configuration["JWT_AUDIENCE"];
if (!builder.Environment.IsDevelopment())
{
    if (string.IsNullOrWhiteSpace(jwtIssuer) || string.IsNullOrWhiteSpace(jwtAudience))
    {
        throw new InvalidOperationException("JWT_ISSUER and JWT_AUDIENCE are required in Production.");
    }

    if (builder.Configuration.GetValue("DB_APPLY_MIGRATIONS", false))
    {
        throw new InvalidOperationException(
            "DB_APPLY_MIGRATIONS must not be enabled in Production. Run reviewed migrations before rollout.");
    }
}
jwtIssuer ??= "http://localhost:8080";
jwtAudience ??= "http://localhost:5173";

var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtSecret));

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateIssuerSigningKey = true,
            ValidateLifetime = true,
            ValidIssuer = jwtIssuer,
            ValidAudience = jwtAudience,
            IssuerSigningKey = signingKey,
            ClockSkew = TimeSpan.Zero
        };
    });

builder.Services.AddAuthorization();
builder.Services.ConfigureHttpJsonOptions(options =>
{
    options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
});
builder.Services.AddCors(options =>
    options.AddPolicy("default", policy =>
    {
        var configuredOrigins = builder.Configuration["CORS_ALLOWED_ORIGINS"];
        if (!builder.Environment.IsDevelopment() && string.IsNullOrWhiteSpace(configuredOrigins))
        {
            throw new InvalidOperationException("CORS_ALLOWED_ORIGINS is required in Production.");
        }

        var origins = (configuredOrigins ?? "http://localhost:5173")
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (origins.Length == 0 || origins.Any(origin =>
                !Uri.TryCreate(origin, UriKind.Absolute, out var uri)
                || (!builder.Environment.IsDevelopment() && uri.Scheme != Uri.UriSchemeHttps)))
        {
            throw new InvalidOperationException("CORS_ALLOWED_ORIGINS must contain valid absolute HTTPS origins in Production.");
        }

        policy.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod();
    }));

builder.Services.AddRateLimiter(options =>
{
    options.AddFixedWindowLimiter("register", limiter =>
    {
        limiter.PermitLimit = 10;
        limiter.Window = TimeSpan.FromHours(1);
        limiter.QueueLimit = 0;
    });
    options.AddFixedWindowLimiter("login", limiter =>
    {
        limiter.PermitLimit = 20;
        limiter.Window = TimeSpan.FromHours(1);
        limiter.QueueLimit = 0;
    });
    options.AddFixedWindowLimiter("sessions", limiter =>
    {
        limiter.PermitLimit = 50;
        limiter.Window = TimeSpan.FromDays(1);
        limiter.QueueLimit = 0;
    });
    options.AddFixedWindowLimiter("scenes", limiter =>
    {
        limiter.PermitLimit = 30;
        limiter.Window = TimeSpan.FromDays(1);
        limiter.QueueLimit = 0;
    });
});

builder.Services.AddHttpClient<OpenAiClient>();
builder.Services.AddSingleton<AzureQueueClient>();
builder.Services.AddSingleton<AzureBlobService>();
builder.Services.AddHealthChecks()
    .AddDbContextCheck<AppDbContext>("sql")
    .AddCheck<HeroStory.Infrastructure.Health.AzureStorageHealthCheck>("azure-storage");
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IStoryService, StoryService>();
builder.Services.AddScoped<IStoryCreationService, StoryCreationService>();
builder.Services.AddScoped<ISceneService, SceneService>();
builder.Services.AddScoped<IModerationService, ModerationService>();
builder.Services.AddScoped<IOpenAiTextService, OpenAiTextService>();
builder.Services.AddScoped<IContinuitySummaryService, ContinuitySummaryService>();
builder.Services.AddScoped<IBlobStorageService, BlobStorageService>();
builder.Services.AddScoped<IUserPortraitService, UserPortraitService>();

var app = builder.Build();

if (builder.Configuration.GetValue("DB_APPLY_MIGRATIONS", false))
{
    await using var scope = app.Services.CreateAsyncScope();
    var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    if (dbContext.Database.IsRelational())
    {
        await dbContext.Database.MigrateAsync();
    }
}

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

if (!app.Environment.IsDevelopment())
{
    app.Use(async (context, next) =>
    {
        context.Response.Headers["X-Content-Type-Options"] = "nosniff";
        context.Response.Headers["X-Frame-Options"] = "DENY";
        context.Response.Headers["Referrer-Policy"] = "no-referrer";
        context.Response.Headers["Content-Security-Policy"] = "default-src 'self'; img-src 'self' data: blob:; connect-src 'self'; style-src 'self' 'unsafe-inline'; script-src 'self';";
        await next();
    });
}

app.UseMiddleware<CorrelationIdMiddleware>();
app.UseMiddleware<ExceptionHandlingMiddleware>();
app.UseCors("default");
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.MapControllers();
app.MapHealthChecks("/health/live", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = _ => false
}).AllowAnonymous();
app.MapHealthChecks("/health/ready").AllowAnonymous();

if (app.Environment.IsDevelopment() && builder.Configuration.GetValue("DEV_AUTH_ENABLED", false))
{
    app.MapPost("/api/auth/dev-login", async (IAuthService authService, CancellationToken cancellationToken) =>
        Results.Ok(await authService.DevelopmentLoginAsync(cancellationToken)))
        .AllowAnonymous();
}

app.Run();

public partial class Program;
