using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using PrinzipPriceWatcher.Api.Data;
using PrinzipPriceWatcher.Api.Models;
using PrinzipPriceWatcher.Api.Services;

namespace PrinzipPriceWatcher.Api.Controllers;

[ApiController]
[Route("api/subscriptions")]
public class SubscriptionsController(
    AppDbContext dbContext,
    IPrinzipPriceParser priceParser,
    IPriceCheckService priceCheckService) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType(typeof(SubscriptionResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Subscribe([FromBody] SubscribeRequest request, CancellationToken cancellationToken)
    {
        if (!TryValidateSubscribeRequest(request, out var normalizedUrl, out var validationError))
        {
            return BadRequest(new ErrorResponse(validationError!));
        }

        var existing = await dbContext.Subscriptions
            .FirstOrDefaultAsync(
                s => s.ApartmentUrl == normalizedUrl && s.Email == request.Email.Trim(),
                cancellationToken);

        if (existing is not null)
        {
            return Conflict(new ErrorResponse("Subscription for this apartment and email already exists."));
        }

        decimal? initialPrice = null;
        try
        {
            initialPrice = await priceParser.FetchCurrentPriceAsync(normalizedUrl, cancellationToken);
        }
        catch (HttpRequestException)
        {
            return BadRequest(new ErrorResponse("Could not fetch apartment page from prinzip.su. Check the URL and try again."));
        }

        if (!initialPrice.HasValue)
        {
            return BadRequest(new ErrorResponse("Could not parse apartment price from the page."));
        }

        var subscription = new Subscription
        {
            ApartmentUrl = normalizedUrl,
            Email = request.Email.Trim(),
            LastKnownPrice = initialPrice,
            LastCheckedAt = DateTime.UtcNow
        };

        dbContext.Subscriptions.Add(subscription);
        await dbContext.SaveChangesAsync(cancellationToken);

        return CreatedAtAction(nameof(GetAll), new { id = subscription.Id }, ToResponse(subscription));
    }

    [HttpGet]
    [ProducesResponseType(typeof(IEnumerable<ApartmentPriceResponse>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IEnumerable<ApartmentPriceResponse>>> GetAll(CancellationToken cancellationToken)
    {
        var items = await dbContext.Subscriptions
            .AsNoTracking()
            .OrderBy(s => s.Id)
            .Select(s => new ApartmentPriceResponse(
                s.Id,
                s.ApartmentUrl,
                s.LastKnownPrice,
                s.LastCheckedAt))
            .ToListAsync(cancellationToken);

        return Ok(items);
    }

    [HttpGet("{id:int}")]
    [ProducesResponseType(typeof(SubscriptionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SubscriptionResponse>> GetById(int id, CancellationToken cancellationToken)
    {
        var subscription = await dbContext.Subscriptions
            .AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == id, cancellationToken);

        return subscription is null ? NotFound() : Ok(ToResponse(subscription));
    }

    /// <summary>
    /// Updates the stored price without contacting prinzip.su.
    /// Use before POST /api/subscriptions/{id}/check to test notification logic.
    /// </summary>
    [HttpPatch("{id:int}/stored-price")]
    [ProducesResponseType(typeof(SubscriptionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SubscriptionResponse>> UpdateStoredPrice(
        int id,
        [FromBody] UpdateStoredPriceRequest request,
        CancellationToken cancellationToken)
    {
        if (request.Price <= 0)
        {
            return BadRequest(new ErrorResponse("Price must be greater than zero."));
        }

        var subscription = await dbContext.Subscriptions.FirstOrDefaultAsync(s => s.Id == id, cancellationToken);
        if (subscription is null)
        {
            return NotFound();
        }

        subscription.LastKnownPrice = request.Price;
        await dbContext.SaveChangesAsync(cancellationToken);

        return Ok(ToResponse(subscription));
    }

    /// <summary>
    /// Fetches the current price from prinzip.su and sends a notification if it differs from the stored value.
    /// </summary>
    [HttpPost("{id:int}/check")]
    [ProducesResponseType(typeof(CheckSubscriptionResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<CheckSubscriptionResponse>> CheckNow(int id, CancellationToken cancellationToken)
    {
        SubscriptionCheckResult checkResult;
        try
        {
            checkResult = await priceCheckService.CheckSubscriptionAsync(id, cancellationToken);
        }
        catch (KeyNotFoundException)
        {
            return NotFound();
        }
        catch (InvalidOperationException ex)
        {
            return BadRequest(new ErrorResponse(ex.Message));
        }
        catch (HttpRequestException)
        {
            return BadRequest(new ErrorResponse("Could not fetch apartment page from prinzip.su."));
        }

        var subscription = await dbContext.Subscriptions
            .AsNoTracking()
            .FirstAsync(s => s.Id == id, cancellationToken);

        return Ok(ToCheckResponse(subscription, checkResult));
    }

    [HttpPost("check-all")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> CheckAll(CancellationToken cancellationToken)
    {
        await priceCheckService.CheckAllSubscriptionsAsync(cancellationToken);
        return NoContent();
    }

    private static bool TryValidateSubscribeRequest(
        SubscribeRequest request,
        out string normalizedUrl,
        out string? error)
    {
        normalizedUrl = string.Empty;
        error = null;

        if (string.IsNullOrWhiteSpace(request.ApartmentUrl) || string.IsNullOrWhiteSpace(request.Email))
        {
            error = "ApartmentUrl and Email are required.";
            return false;
        }

        if (!new EmailAddressAttribute().IsValid(request.Email.Trim()))
        {
            error = "Email format is invalid.";
            return false;
        }

        var normalized = PrinzipPriceParser.NormalizeApartmentUrl(request.ApartmentUrl.Trim());
        if (normalized is null)
        {
            error = "ApartmentUrl must be a direct link to an apartment, e.g. https://prinzip.su/flats/park_kultury/66676/";
            return false;
        }

        normalizedUrl = normalized;
        return true;
    }

    private static SubscriptionResponse ToResponse(Subscription subscription) =>
        new(
            subscription.Id,
            subscription.ApartmentUrl,
            subscription.Email,
            subscription.LastKnownPrice,
            subscription.CreatedAt,
            subscription.LastCheckedAt,
            subscription.LastNotifiedAt);

    private static CheckSubscriptionResponse ToCheckResponse(
        Subscription subscription,
        SubscriptionCheckResult checkResult) =>
        new(
            subscription.Id,
            subscription.ApartmentUrl,
            subscription.Email,
            subscription.LastKnownPrice,
            subscription.CreatedAt,
            subscription.LastCheckedAt,
            subscription.LastNotifiedAt,
            checkResult.PreviousLastKnownPrice,
            checkResult.FetchedPrice,
            checkResult.PriceChanged,
            checkResult.NotificationSent);
}
