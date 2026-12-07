extern alias AzureIdentity;

using Azure.Storage.Queues;
using Azure.Storage.Queues.Models;
using Microsoft.Extensions.Configuration;

namespace HeroStory.Infrastructure.Clients;

public class AzureQueueClient
{
    private readonly QueueClient _queueClient;
    private readonly QueueClient _poisonQueueClient;
    private readonly IConfiguration _configuration;

    public AzureQueueClient(IConfiguration configuration)
    {
        _configuration = configuration;
        var connectionString = _configuration["AZURE_QUEUE_CONNECTION_STRING"];
        var serviceUri = _configuration["AZURE_QUEUE_SERVICE_URI"];
        var queueName = _configuration["AZURE_QUEUE_IMAGE_JOBS_NAME"] ?? "image-generation-jobs";
        var poisonQueueName = _configuration["AZURE_QUEUE_POISON_NAME"] ?? "image-generation-jobs-poison";
        if (!string.IsNullOrWhiteSpace(connectionString))
        {
            if (!IsDevelopment(configuration))
            {
                throw new InvalidOperationException(
                    "AZURE_QUEUE_CONNECTION_STRING is Development-only. Set AZURE_QUEUE_SERVICE_URI for Production.");
            }

            _queueClient = new QueueClient(connectionString, queueName);
            _poisonQueueClient = new QueueClient(connectionString, poisonQueueName);
            _queueClient.CreateIfNotExists();
            _poisonQueueClient.CreateIfNotExists();
            return;
        }

        if (!Uri.TryCreate(serviceUri, UriKind.Absolute, out var uri))
        {
            throw new InvalidOperationException(
                "AZURE_QUEUE_SERVICE_URI or AZURE_QUEUE_CONNECTION_STRING is required.");
        }

        var credentialOptions = new AzureIdentity::Azure.Identity.DefaultAzureCredentialOptions
        {
            ManagedIdentityClientId = configuration["AZURE_CLIENT_ID"]
        };
        var serviceClient = new QueueServiceClient(
            uri,
            new AzureIdentity::Azure.Identity.DefaultAzureCredential(credentialOptions));
        _queueClient = serviceClient.GetQueueClient(queueName);
        _poisonQueueClient = serviceClient.GetQueueClient(poisonQueueName);
    }

    /// <summary>Test-double constructor; the public constructor provisions queues over the network.</summary>
    protected AzureQueueClient()
    {
        _configuration = new ConfigurationBuilder().Build();
        _queueClient = new QueueClient("UseDevelopmentStorage=true", "unit-test-image-generation-jobs");
        _poisonQueueClient = new QueueClient("UseDevelopmentStorage=true", "unit-test-image-generation-jobs-poison");
    }

    public virtual Task EnqueueAsync(string message, CancellationToken cancellationToken)
        => _queueClient.SendMessageAsync(message, cancellationToken: cancellationToken);

    public virtual async Task<IReadOnlyList<QueueMessage>> DequeueAsync(int maxMessages, CancellationToken cancellationToken)
    {
        var visibilityTimeout = int.TryParse(_configuration["AZURE_QUEUE_VISIBILITY_TIMEOUT_SECONDS"], out var parsed) ? parsed : 30;
        var result = await _queueClient.ReceiveMessagesAsync(maxMessages, TimeSpan.FromSeconds(visibilityTimeout), cancellationToken);
        return result.Value;
    }

    public virtual Task DeleteMessageAsync(string messageId, string popReceipt, CancellationToken cancellationToken)
        => _queueClient.DeleteMessageAsync(messageId, popReceipt, cancellationToken);

    public virtual Task MoveToPoisonAsync(string message, CancellationToken cancellationToken)
        => _poisonQueueClient.SendMessageAsync(message, cancellationToken: cancellationToken);

    public virtual async Task CheckHealthAsync(CancellationToken cancellationToken)
    {
        var response = await _queueClient.ExistsAsync(cancellationToken);
        if (!response.Value)
        {
            throw new InvalidOperationException($"Queue '{_queueClient.Name}' does not exist.");
        }
    }

    private static bool IsDevelopment(IConfiguration configuration)
    {
        var environment = configuration["ASPNETCORE_ENVIRONMENT"]
            ?? configuration["DOTNET_ENVIRONMENT"]
            ?? "Development";
        return string.Equals(environment, "Development", StringComparison.OrdinalIgnoreCase);
    }
}
