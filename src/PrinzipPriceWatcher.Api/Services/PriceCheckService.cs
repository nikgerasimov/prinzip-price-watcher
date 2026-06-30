using Microsoft.EntityFrameworkCore;
using PrinzipPriceWatcher.Api.Data;
using PrinzipPriceWatcher.Api.Models;

namespace PrinzipPriceWatcher.Api.Services;

public interface IPriceCheckService
{
    Task CheckAllSubscriptionsAsync(CancellationToken cancellationToken = default);

    Task<SubscriptionCheckResult> CheckSubscriptionAsync(int subscriptionId, CancellationToken cancellationToken = default);
}

public class PriceCheckService(
    AppDbContext dbContext,
    IPrinzipPriceParser priceParser,
    IEmailNotifier emailNotifier,
    ILogger<PriceCheckService> logger) : IPriceCheckService
{
    public async Task CheckAllSubscriptionsAsync(CancellationToken cancellationToken = default)
    {
        var subscriptionIds = await dbContext.Subscriptions
            .AsNoTracking()
            .Select(s => s.Id)
            .ToListAsync(cancellationToken);

        foreach (var id in subscriptionIds)
        {
            try
            {
                await CheckSubscriptionAsync(id, cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Failed to check subscription {SubscriptionId}", id);
            }
        }
    }

    public async Task<SubscriptionCheckResult> CheckSubscriptionAsync(int subscriptionId, CancellationToken cancellationToken = default)
    {
        var subscription = await dbContext.Subscriptions
            .FirstOrDefaultAsync(s => s.Id == subscriptionId, cancellationToken);

        if (subscription is null)
        {
            throw new KeyNotFoundException($"Subscription {subscriptionId} was not found.");
        }

        var previousLastKnownPrice = subscription.LastKnownPrice;

        var normalizedUrl = PrinzipPriceParser.NormalizeApartmentUrl(subscription.ApartmentUrl);
        if (normalizedUrl is null)
        {
            throw new InvalidOperationException($"Subscription {subscriptionId} has an invalid apartment URL.");
        }

        if (!string.Equals(subscription.ApartmentUrl, normalizedUrl, StringComparison.Ordinal))
        {
            subscription.ApartmentUrl = normalizedUrl;
        }

        var currentPrice = await priceParser.FetchCurrentPriceAsync(normalizedUrl, cancellationToken);
        subscription.LastCheckedAt = DateTime.UtcNow;

        if (!currentPrice.HasValue)
        {
            logger.LogWarning("Could not parse price for subscription {SubscriptionId} ({Url})", subscriptionId, normalizedUrl);
            await dbContext.SaveChangesAsync(cancellationToken);
            return new SubscriptionCheckResult(previousLastKnownPrice, null, false, false);
        }

        var priceChanged = subscription.LastKnownPrice.HasValue
            && subscription.LastKnownPrice.Value != currentPrice.Value;
        var notificationSent = false;

        if (priceChanged)
        {
            await emailNotifier.SendPriceChangeNotificationAsync(
                subscription.Email,
                subscription.ApartmentUrl,
                subscription.LastKnownPrice!.Value,
                currentPrice.Value,
                cancellationToken);

            subscription.LastNotifiedAt = DateTime.UtcNow;
            notificationSent = true;
            logger.LogInformation(
                "Price changed for subscription {SubscriptionId}: {OldPrice} -> {NewPrice}",
                subscriptionId,
                subscription.LastKnownPrice,
                currentPrice);
        }

        subscription.LastKnownPrice = currentPrice.Value;
        await dbContext.SaveChangesAsync(cancellationToken);

        return new SubscriptionCheckResult(
            previousLastKnownPrice,
            currentPrice.Value,
            priceChanged,
            notificationSent);
    }
}

public class PriceCheckBackgroundService(
    IServiceScopeFactory scopeFactory,
    IConfiguration configuration,
    ILogger<PriceCheckBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var intervalSeconds = configuration.GetValue("PriceCheck:IntervalSeconds", 300);
        var interval = TimeSpan.FromSeconds(Math.Max(30, intervalSeconds));

        logger.LogInformation("Price check background service started. Interval: {Interval}", interval);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var scope = scopeFactory.CreateScope();
                var priceCheckService = scope.ServiceProvider.GetRequiredService<IPriceCheckService>();
                await priceCheckService.CheckAllSubscriptionsAsync(stoppingToken);
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                logger.LogError(ex, "Unexpected error during scheduled price check");
            }

            try
            {
                await Task.Delay(interval, stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }
}
