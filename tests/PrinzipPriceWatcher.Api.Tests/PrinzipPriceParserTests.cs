using PrinzipPriceWatcher.Api.Services;
using Xunit;

namespace PrinzipPriceWatcher.Api.Tests;

public class PrinzipPriceParserTests
{
    private const string SampleJsonLd = """
        <html><head>
        <script type="application/ld+json">
        {"@context":"https://schema.org","@graph":[
          {"@type":"Product","name":"Квартира-студия","offers":{"@type":"Offer","price":"3610035.00","priceCurrency":"RUB"}}
        ]}
        </script>
        </head><body></body></html>
        """;

    [Fact]
    public void ExtractPriceFromHtml_ParsesJsonLdOffer()
    {
        var price = PrinzipPriceParser.ExtractPriceFromHtml(SampleJsonLd);
        Assert.Equal(3610035.00m, price);
    }

    [Theory]
    [InlineData("https://prinzip.su/flats/park_kultury/66676", "https://prinzip.su/flats/park_kultury/66676/")]
    [InlineData("https://prinzip.su/flats/park_kultury/66676/", "https://prinzip.su/flats/park_kultury/66676/")]
    [InlineData("https://www.prinzip.su/flats/shartashpark/65092/", "https://prinzip.su/flats/shartashpark/65092/")]
    public void NormalizeApartmentUrl_AcceptsValidLinks(string input, string expected)
    {
        Assert.Equal(expected, PrinzipPriceParser.NormalizeApartmentUrl(input));
    }

    [Theory]
    [InlineData("https://prinzip.su/flats/")]
    [InlineData("https://prinzip.su/flats/park_kultury/")]
    [InlineData("https://example.com/flats/park_kultury/66676/")]
    public void NormalizeApartmentUrl_RejectsInvalidLinks(string input)
    {
        Assert.Null(PrinzipPriceParser.NormalizeApartmentUrl(input));
    }
}
