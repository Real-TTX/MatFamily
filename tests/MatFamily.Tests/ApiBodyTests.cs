using System.Text.Json;
using MatFamily.Services.Apps;

namespace MatFamily.Tests;

/// <summary>What an app sends, read by the API for apps.</summary>
public sealed class ApiBodyTests
{
    /// <summary>PostgreSQL takes no text with a NUL, so it must not reach it.</summary>
    [Fact]
    public void A_nul_in_a_text_is_left_out()
    {
        var body = ApiBody.From(JsonSerializer.SerializeToElement(new { text = "2 l\0 Milch", lines = new[] { "Me\0hl" } }))!;
        Assert.Equal("2 l Milch", body.Text("text"));
        Assert.Equal(["Mehl"], body.Texts("lines")!);
    }
}
