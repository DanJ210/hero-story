using HeroStory.Api.Services;
using HeroStory.Core.Entities;
using HeroStory.Core.Enums;
using HeroStory.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace HeroStory.Worker;

public class PlaceholderImageStrategy : IImageGeneratorStrategy
{
    private readonly IBlobStorageService _blobStorageService;
    private readonly AppDbContext _dbContext;
    private readonly int _urlExpiryHours;

    public PlaceholderImageStrategy(
        IBlobStorageService blobStorageService,
        AppDbContext dbContext,
        IConfiguration? configuration = null)
    {
        _blobStorageService = blobStorageService;
        _dbContext = dbContext;
        _urlExpiryHours = int.TryParse(
            configuration?["AZURE_BLOB_SAS_EXPIRY_HOURS"],
            out var parsed) && parsed > 0 ? parsed : 24;
    }

    public string Name => "placeholder";

    public async Task GenerateAsync(GenerationJob job, CancellationToken cancellationToken)
    {
        var scene = await _dbContext.Scenes.SingleAsync(x => x.Id == job.SceneId, cancellationToken);
        if (!scene.IsActive)
        {
            job.Status = JobStatus.Completed;
            job.CompletedAt = DateTime.UtcNow;
            job.UpdatedAt = DateTime.UtcNow;
            await _dbContext.SaveChangesAsync(cancellationToken);
            return;
        }

        var placeholderPath = Path.Combine(AppContext.BaseDirectory, "assets", "placeholder.png");
        await using var stream = File.OpenRead(placeholderPath);
        var blobName = $"scenes/{job.SceneId}/placeholder.png";
        await _blobStorageService.UploadPlaceholderAsync(blobName, stream, "image/png", cancellationToken);
        var url = await _blobStorageService.GenerateImageAccessUrlAsync(blobName, cancellationToken);
        scene.ImageUrl = url;
        scene.ImageUrlExpiresAt = DateTime.UtcNow.AddHours(_urlExpiryHours);
        scene.UpdatedAt = DateTime.UtcNow;
        job.Status = JobStatus.Completed;
        job.CompletedAt = DateTime.UtcNow;
        job.UpdatedAt = DateTime.UtcNow;
        await _dbContext.SaveChangesAsync(cancellationToken);
    }
}
