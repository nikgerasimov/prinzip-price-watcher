namespace PrinzipPriceWatcher.Api.Data;

public class Subscription
{
    public int Id { get; set; }

    public required string ApartmentUrl { get; set; }

    public required string Email { get; set; }

    public decimal? LastKnownPrice { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime? LastCheckedAt { get; set; }

    public DateTime? LastNotifiedAt { get; set; }
}
