using MatFamily.Api;
using MatFamily.Services;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;

namespace MatFamily.Tests;

/// <summary>The stream of an open window (Api/LiveStream.cs).</summary>
public sealed class LiveStreamTests
{
    /// <summary>It ends by itself, so that whoever was locked out is asked again who they are; the answer is whole, and nothing of the window is left.</summary>
    [Fact]
    public async Task A_stream_ends_after_its_time()
    {
        await using var services = new ServiceCollection().AddLogging().AddSingleton<LiveService>().BuildServiceProvider();
        var live = services.GetRequiredService<LiveService>();
        using var body = new MemoryStream();
        var http = new DefaultHttpContext { RequestServices = services };
        http.Response.Body = body;
        var stream = LiveStream.RunAsync(http, 1, "tab", TimeSpan.FromMilliseconds(400));
        Assert.Equal(1, live.Count);
        await stream.WaitAsync(TimeSpan.FromSeconds(20));
        Assert.Equal(0, live.Count);
        Assert.False(http.RequestAborted.IsCancellationRequested);
        var sent = System.Text.Encoding.UTF8.GetString(body.ToArray());
        Assert.StartsWith("retry: ", sent, StringComparison.Ordinal);
    }
}
