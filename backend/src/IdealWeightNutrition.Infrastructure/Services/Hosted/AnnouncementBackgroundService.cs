using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace IdealWeightNutrition.Infrastructure.Services.Hosted;

/// <summary>Sends the announcements staff started, one after the other. Without one it does nothing.</summary>
internal sealed class AnnouncementBackgroundService(
    AnnouncementQueue queue,
    IServiceProvider services,
    ILogger<AnnouncementBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var announcement in queue.ReadAllAsync(stoppingToken))
            {
                try
                {
                    using var scope = services.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<AnnouncementSender>().SendAsync(announcement, stoppingToken);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogError(ex, "Announcement {Key} failed", announcement.Key);
                }
                finally
                {
                    queue.Close(announcement.Key);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The server is shutting down.
        }
    }
}
