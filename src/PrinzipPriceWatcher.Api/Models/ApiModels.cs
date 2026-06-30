namespace PrinzipPriceWatcher.Api.Models;

public record SubscribeRequest(string ApartmentUrl, string Email);

public record SubscriptionResponse(
    int Id,
    string ApartmentUrl,
    string Email,
    decimal? LastKnownPrice,
    DateTime CreatedAt,
    DateTime? LastCheckedAt,
    DateTime? LastNotifiedAt);

public record ApartmentPriceResponse(
    int SubscriptionId,
    string ApartmentUrl,
    decimal? CurrentPrice,
    DateTime? LastCheckedAt);

public record UpdateStoredPriceRequest(decimal Price);

public record SubscriptionCheckResult(
    decimal? PreviousLastKnownPrice,
    decimal? FetchedPrice,
    bool PriceChanged,
    bool NotificationSent);

public record CheckSubscriptionResponse(
    int Id,
    string ApartmentUrl,
    string Email,
    decimal? LastKnownPrice,
    DateTime CreatedAt,
    DateTime? LastCheckedAt,
    DateTime? LastNotifiedAt,
    decimal? PreviousLastKnownPrice,
    decimal? FetchedPrice,
    bool PriceChanged,
    bool NotificationSent);

public record ErrorResponse(string Message);
