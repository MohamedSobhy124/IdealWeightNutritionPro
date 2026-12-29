using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace IdealWeightNutrition.Infrastructure.Services.Hosted;

/// <summary>Sends the password emails customers asked for, one after the other. Without one it does nothing.</summary>
internal sealed class PasswordResetBackgroundService(
    PasswordResetQueue queue,
    IServiceProvider services,
    ILogger<PasswordResetBackgroundService> logger) : BackgroundService
{
    /// <summary>A mail server that does not answer must not hold up the next customer for long.</summary>
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(30);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await foreach (var email in queue.ReadAllAsync(stoppingToken))
            {
                try
                {
                    using var limit = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken);
                    limit.CancelAfter(Limit);
                    using var scope = services.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<PasswordResetSender>().SendAsync(email, limit.Token);
                }
                catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
                {
                    logger.LogError(ex, "The password email to {Email} could not be sent", LogMask.Email(email));
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // The server is shutting down.
        }
    }
}
