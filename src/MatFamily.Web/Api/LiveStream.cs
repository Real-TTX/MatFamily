using MatFamily.Services;
using Microsoft.AspNetCore.Http.Features;

namespace MatFamily.Api;

/// <summary>The stream of an open window or app (Server-Sent Events): "changed" after every change of others in a circle of the person, a comment every 25 s keeps proxies from closing it.</summary>
public static class LiveStream
{
    public static async Task RunAsync(HttpContext http, long personId, string tab)
    {
        var live = http.RequestServices.GetRequiredService<LiveService>();
        var ct = http.RequestAborted;
        http.Response.Headers.ContentType = "text/event-stream";
        http.Response.Headers.CacheControl = "no-cache, no-transform";
        http.Response.Headers["X-Accel-Buffering"] = "no";
        http.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
        var (id, reader) = live.Open(personId, tab);
        try
        {
            await http.Response.WriteAsync("retry: 5000\n: open\n\n", ct);
            await http.Response.Body.FlushAsync(ct);
            var wait = reader.WaitToReadAsync(ct).AsTask();
            while (!ct.IsCancellationRequested)
            {
                if (await Task.WhenAny(wait, Task.Delay(TimeSpan.FromSeconds(25), ct)) == wait)
                {
                    if (!await wait)
                    {
                        break;
                    }

                    while (reader.TryRead(out var message))
                    {
                        await http.Response.WriteAsync(message, ct);
                    }

                    wait = reader.WaitToReadAsync(ct).AsTask();
                }
                else
                {
                    await http.Response.WriteAsync(": ping\n\n", ct);
                }

                await http.Response.Body.FlushAsync(ct);
            }
        }
        catch (OperationCanceledException)
        {
            // the window is closed
        }
        finally
        {
            live.Close(personId, id);
        }
    }
}
