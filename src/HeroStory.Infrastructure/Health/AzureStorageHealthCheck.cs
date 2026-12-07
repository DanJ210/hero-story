using HeroStory.Infrastructure.Clients;
using HeroStory.Infrastructure.Storage;
using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace HeroStory.Infrastructure.Health;

public sealed class AzureStorageHealthCheck(
    AzureQueueClient queueClient,
    AzureBlobService blobService)
    : IHealthCheck
{
    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        await queueClient.CheckHealthAsync(cancellationToken);
        await blobService.CheckHealthAsync(cancellationToken);
        return HealthCheckResult.Healthy();
    }
}
