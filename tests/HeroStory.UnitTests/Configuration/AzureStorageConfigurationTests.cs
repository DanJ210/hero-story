using System.Linq;
using HeroStory.Infrastructure.Clients;
using HeroStory.Infrastructure.Storage;
using Microsoft.Extensions.Configuration;

namespace HeroStory.UnitTests.Configuration;

public class AzureStorageConfigurationTests
{
    [Fact]
    public void QueueClient_AcceptsServiceUriForProduction()
    {
        var configuration = Configuration(
            ("ASPNETCORE_ENVIRONMENT", "Production"),
            ("AZURE_QUEUE_SERVICE_URI", "https://herostory.queue.core.windows.net"));

        var client = new AzureQueueClient(configuration);

        Assert.NotNull(client);
    }

    [Fact]
    public void QueueClient_RejectsConnectionStringForProduction()
    {
        var configuration = Configuration(
            ("ASPNETCORE_ENVIRONMENT", "Production"),
            ("AZURE_QUEUE_CONNECTION_STRING", "UseDevelopmentStorage=true"));

        var exception = Assert.Throws<InvalidOperationException>(
            () => new AzureQueueClient(configuration));

        Assert.Contains("Development-only", exception.Message);
    }

    [Fact]
    public void BlobService_AcceptsServiceUriForProduction()
    {
        var configuration = Configuration(
            ("ASPNETCORE_ENVIRONMENT", "Production"),
            ("AZURE_BLOB_SERVICE_URI", "https://herostory.blob.core.windows.net"));

        var client = new AzureBlobService(configuration);

        Assert.NotNull(client);
    }

    [Fact]
    public void BlobService_RejectsConnectionStringForProduction()
    {
        var configuration = Configuration(
            ("ASPNETCORE_ENVIRONMENT", "Production"),
            ("AZURE_BLOB_CONNECTION_STRING", "UseDevelopmentStorage=true"));

        var exception = Assert.Throws<InvalidOperationException>(
            () => new AzureBlobService(configuration));

        Assert.Contains("Development-only", exception.Message);
    }

    private static IConfiguration Configuration(params (string Key, string? Value)[] values)
        => new ConfigurationBuilder()
            .AddInMemoryCollection(values.ToDictionary(value => value.Key, value => value.Value))
            .Build();
}
