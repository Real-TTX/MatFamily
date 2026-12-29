using MatFamily.Localization;

namespace MatFamily.Tests;

/// <summary>The domain writes dates in words: in the language of the request, like the catalog.</summary>
public sealed class DomainTextTests
{
    [Fact]
    public void The_domain_speaks_the_language_of_the_request()
    {
        var day = new DateOnly(2027, 3, 1);
        Assert.Equal("Montag, 1. März", Languages.In("de", () => Dates.Long(day)));
        Assert.Equal("Monday, 1 March", Languages.In("en", () => Dates.Long(day)));
    }
}
