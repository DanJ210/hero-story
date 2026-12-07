using global::HeroStory.Api.Services;
using global::HeroStory.Infrastructure.Clients;
using global::HeroStory.Infrastructure.Data;
using global::HeroStory.Infrastructure.Storage;
using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Configuration.AddEnvironmentVariables();
var configuration = builder.Configuration;
var connectionString = SqlConnectionStringResolver.Resolve(configuration)
    ?? throw new InvalidOperationException("ConnectionStrings:Default or DB_CONNECTION_STRING is required.");

builder.Services.Configure<global::HeroStory.Worker.WorkerOptions>(options =>
{
    options.PollIntervalSeconds = int.TryParse(configuration["AZURE_QUEUE_POLL_INTERVAL_SECONDS"], out var poll) ? poll : 5;
    options.MaxDequeueCount = int.TryParse(configuration["AZURE_QUEUE_MAX_DEQUEUE_COUNT"], out var max) ? max : 3;
});
builder.Services.AddDbContext<AppDbContext>(options => options.UseSqlServer(connectionString));
builder.Services.AddSingleton<AzureQueueClient>();
builder.Services.AddSingleton<AzureBlobService>();
builder.Services.AddScoped<IBlobStorageService, BlobStorageService>();
builder.Services.AddHttpClient<OpenAiClient>();
builder.Services.AddScoped<global::HeroStory.Worker.IImageGeneratorStrategy, global::HeroStory.Worker.PlaceholderImageStrategy>();
builder.Services.AddScoped<global::HeroStory.Worker.IImageGeneratorStrategy, global::HeroStory.Worker.OpenAiImageStrategy>();
builder.Services.AddHostedService<global::HeroStory.Worker.ImageGenerationWorker>();
builder.Services.AddHealthChecks()
    .AddDbContextCheck<AppDbContext>("sql")
    .AddCheck<global::HeroStory.Infrastructure.Health.AzureStorageHealthCheck>("azure-storage");

var app = builder.Build();
app.MapHealthChecks("/health/live", new Microsoft.AspNetCore.Diagnostics.HealthChecks.HealthCheckOptions
{
    Predicate = _ => false
}).AllowAnonymous();
app.MapHealthChecks("/health/ready").AllowAnonymous();
app.Run();
