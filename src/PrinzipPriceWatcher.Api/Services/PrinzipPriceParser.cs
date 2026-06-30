using System.Text.Json;
using System.Text.RegularExpressions;

namespace PrinzipPriceWatcher.Api.Services;

public interface IPrinzipPriceParser
{
    Task<decimal?> FetchCurrentPriceAsync(string apartmentUrl, CancellationToken cancellationToken = default);
}

public partial class PrinzipPriceParser(HttpClient httpClient) : IPrinzipPriceParser
{
    private static readonly Regex ApartmentUrlPattern = ApartmentUrlRegex();

    public async Task<decimal?> FetchCurrentPriceAsync(string apartmentUrl, CancellationToken cancellationToken = default)
    {
        var normalizedUrl = NormalizeApartmentUrl(apartmentUrl);
        if (normalizedUrl is null)
        {
            throw new ArgumentException("URL must point to a specific apartment on prinzip.su, e.g. https://prinzip.su/flats/park_kultury/66676/");
        }

        using var request = new HttpRequestMessage(HttpMethod.Get, normalizedUrl);
        request.Headers.TryAddWithoutValidation("User-Agent", "PrinzipPriceWatcher/1.0 (+https://github.com)");

        using var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();

        var html = await response.Content.ReadAsStringAsync(cancellationToken);
        return ExtractPriceFromHtml(html);
    }

    internal static string? NormalizeApartmentUrl(string apartmentUrl)
    {
        if (!Uri.TryCreate(apartmentUrl, UriKind.Absolute, out var uri))
        {
            return null;
        }

        if (!uri.Host.Equals("prinzip.su", StringComparison.OrdinalIgnoreCase)
            && !uri.Host.Equals("www.prinzip.su", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var path = uri.AbsolutePath.TrimEnd('/');
        if (!ApartmentUrlPattern.IsMatch(path))
        {
            return null;
        }

        return $"https://prinzip.su{path}/";
    }

    internal static decimal? ExtractPriceFromHtml(string html)
    {
        var jsonLdBlocks = JsonLdRegex().Matches(html);
        foreach (Match match in jsonLdBlocks)
        {
            try
            {
                using var document = JsonDocument.Parse(match.Groups[1].Value);
                var price = FindOfferPrice(document.RootElement);
                if (price.HasValue)
                {
                    return price;
                }
            }
            catch (JsonException)
            {
                // try next block
            }
        }

        return null;
    }

    private static decimal? FindOfferPrice(JsonElement element)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            if (element.TryGetProperty("offers", out var offers))
            {
                var price = ReadPriceFromOffers(offers);
                if (price.HasValue)
                {
                    return price;
                }
            }

            if (element.TryGetProperty("@graph", out var graph) && graph.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in graph.EnumerateArray())
                {
                    var price = FindOfferPrice(item);
                    if (price.HasValue)
                    {
                        return price;
                    }
                }
            }

            foreach (var property in element.EnumerateObject())
            {
                if (property.Value.ValueKind is JsonValueKind.Object or JsonValueKind.Array)
                {
                    var price = FindOfferPrice(property.Value);
                    if (price.HasValue)
                    {
                        return price;
                    }
                }
            }
        }
        else if (element.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in element.EnumerateArray())
            {
                var price = FindOfferPrice(item);
                if (price.HasValue)
                {
                    return price;
                }
            }
        }

        return null;
    }

    private static decimal? ReadPriceFromOffers(JsonElement offers)
    {
        if (offers.ValueKind == JsonValueKind.Array)
        {
            foreach (var offer in offers.EnumerateArray())
            {
                var price = ReadSingleOfferPrice(offer);
                if (price.HasValue)
                {
                    return price;
                }
            }

            return null;
        }

        return ReadSingleOfferPrice(offers);
    }

    private static decimal? ReadSingleOfferPrice(JsonElement offer)
    {
        if (!offer.TryGetProperty("price", out var priceElement))
        {
            return null;
        }

        return priceElement.ValueKind switch
        {
            JsonValueKind.Number => priceElement.GetDecimal(),
            JsonValueKind.String when decimal.TryParse(
                priceElement.GetString(),
                System.Globalization.NumberStyles.Any,
                System.Globalization.CultureInfo.InvariantCulture,
                out var parsed) => parsed,
            _ => null
        };
    }

    [GeneratedRegex(@"<script[^>]*type=[""']application/ld\+json[""'][^>]*>(.*?)</script>", RegexOptions.IgnoreCase | RegexOptions.Singleline)]
    private static partial Regex JsonLdRegex();

    [GeneratedRegex(@"^/flats/[^/]+/\d+$", RegexOptions.IgnoreCase)]
    private static partial Regex ApartmentUrlRegex();
}
