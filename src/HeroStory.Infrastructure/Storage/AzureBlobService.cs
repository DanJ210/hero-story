extern alias AzureIdentity;

using Azure.Storage.Blobs;
using Azure.Storage.Sas;
using Microsoft.Extensions.Configuration;

namespace HeroStory.Infrastructure.Storage;

public class AzureBlobService
{
    private readonly BlobServiceClient _blobServiceClient;
    private readonly IConfiguration _configuration;
    private readonly string _healthContainerName;

    public AzureBlobService(IConfiguration configuration)
    {
        _configuration = configuration;
        var connectionString = configuration["AZURE_BLOB_CONNECTION_STRING"];
        var serviceUri = configuration["AZURE_BLOB_SERVICE_URI"];
        _healthContainerName = configuration["AZURE_BLOB_IMAGES_CONTAINER"] ?? "hero-story-images";
        if (!string.IsNullOrWhiteSpace(connectionString))
        {
            if (!IsDevelopment(configuration))
            {
                throw new InvalidOperationException(
                    "AZURE_BLOB_CONNECTION_STRING is Development-only. Set AZURE_BLOB_SERVICE_URI for Production.");
            }

            _blobServiceClient = new BlobServiceClient(connectionString);
            return;
        }

        if (!Uri.TryCreate(serviceUri, UriKind.Absolute, out var uri))
        {
            throw new InvalidOperationException(
                "AZURE_BLOB_SERVICE_URI or AZURE_BLOB_CONNECTION_STRING is required.");
        }

        var credentialOptions = new AzureIdentity::Azure.Identity.DefaultAzureCredentialOptions
        {
            ManagedIdentityClientId = configuration["AZURE_CLIENT_ID"]
        };
        _blobServiceClient = new BlobServiceClient(
            uri,
            new AzureIdentity::Azure.Identity.DefaultAzureCredential(credentialOptions));
    }

    public virtual async Task<string> UploadAsync(string containerName, string blobName, Stream content, string contentType, CancellationToken cancellationToken)
    {
        var container = _blobServiceClient.GetBlobContainerClient(containerName);
        await container.CreateIfNotExistsAsync(cancellationToken: cancellationToken);
        var blobClient = container.GetBlobClient(blobName);
        await blobClient.UploadAsync(content, overwrite: true, cancellationToken);
        await blobClient.SetHttpHeadersAsync(new Azure.Storage.Blobs.Models.BlobHttpHeaders { ContentType = contentType }, cancellationToken: cancellationToken);
        return blobClient.Uri.ToString();
    }

    public virtual string GenerateSasUrl(string containerName, string blobName)
    {
        var expiryHours = int.TryParse(_configuration["AZURE_BLOB_SAS_EXPIRY_HOURS"], out var parsed)
            && parsed > 0 ? parsed : 24;
        var container = _blobServiceClient.GetBlobContainerClient(containerName);
        var blobClient = container.GetBlobClient(blobName);
        if (!blobClient.CanGenerateSasUri)
        {
            throw new InvalidOperationException(
                "An account-key SAS cannot be created for this client. Use GenerateSasUrlAsync for managed identity.");
        }

        var sas = new BlobSasBuilder
        {
            BlobContainerName = containerName,
            BlobName = blobName,
            Resource = "b",
            ExpiresOn = DateTimeOffset.UtcNow.AddHours(expiryHours)
        };
        sas.SetPermissions(BlobSasPermissions.Read);
        return blobClient.GenerateSasUri(sas).ToString();
    }

    public virtual async Task<string> GenerateSasUrlAsync(
        string containerName,
        string blobName,
        CancellationToken cancellationToken)
    {
        var container = _blobServiceClient.GetBlobContainerClient(containerName);
        var blobClient = container.GetBlobClient(blobName);
        if (blobClient.CanGenerateSasUri)
        {
            return GenerateSasUrl(containerName, blobName);
        }

        var expiryHours = int.TryParse(
            _configuration["AZURE_BLOB_SAS_EXPIRY_HOURS"],
            out var parsed) && parsed > 0 ? parsed : 1;
        var startsOn = DateTimeOffset.UtcNow.AddMinutes(-5);
        var expiresOn = DateTimeOffset.UtcNow.AddHours(expiryHours);
        var delegationKey = await _blobServiceClient.GetUserDelegationKeyAsync(
            startsOn,
            expiresOn,
            cancellationToken);
        var sas = new BlobSasBuilder
        {
            BlobContainerName = containerName,
            BlobName = blobName,
            Resource = "b",
            StartsOn = startsOn,
            ExpiresOn = expiresOn
        };
        sas.SetPermissions(BlobSasPermissions.Read);
        var sasQuery = sas.ToSasQueryParameters(
            delegationKey.Value,
            _blobServiceClient.AccountName);
        return new UriBuilder(blobClient.Uri)
        {
            Query = sasQuery.ToString()
        }.Uri.ToString();
    }

    public virtual Task DeleteAsync(string containerName, string blobName, CancellationToken cancellationToken)
    {
        var container = _blobServiceClient.GetBlobContainerClient(containerName);
        var blobClient = container.GetBlobClient(blobName);
        return blobClient.DeleteIfExistsAsync(cancellationToken: cancellationToken);
    }

    public virtual async Task<Stream> DownloadAsync(string containerName, string blobName, CancellationToken cancellationToken)
    {
        var container = _blobServiceClient.GetBlobContainerClient(containerName);
        var blobClient = container.GetBlobClient(blobName);
        var response = await blobClient.DownloadStreamingAsync(cancellationToken: cancellationToken);
        var copy = new MemoryStream();
        await response.Value.Content.CopyToAsync(copy, cancellationToken);
        copy.Position = 0;
        return copy;
    }

    public virtual async Task CheckHealthAsync(CancellationToken cancellationToken)
    {
        var container = _blobServiceClient.GetBlobContainerClient(_healthContainerName);
        var response = await container.ExistsAsync(cancellationToken);
        if (!response.Value)
        {
            throw new InvalidOperationException($"Blob container '{_healthContainerName}' does not exist.");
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
