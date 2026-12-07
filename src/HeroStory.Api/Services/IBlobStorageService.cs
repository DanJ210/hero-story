namespace HeroStory.Api.Services;

public interface IBlobStorageService
{
    Task<string> UploadImageAsync(string blobName, Stream content, string contentType, CancellationToken cancellationToken);
    Task<string> GenerateImageUrlAsync(string blobName, CancellationToken cancellationToken);
    Task DeleteImageAsync(string blobName, CancellationToken cancellationToken);
    Task<string> UploadPlaceholderAsync(string blobName, Stream content, string contentType, CancellationToken cancellationToken);
    Task<string> GenerateImageAccessUrlAsync(string blobName, CancellationToken cancellationToken);
}
