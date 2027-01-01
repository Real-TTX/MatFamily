using MatFamily.Services;
using Microsoft.AspNetCore.Http.Features;

namespace MatFamily.Api;

/// <summary>
/// The stream of an open window or app (Server-Sent Events): "changed" after every change of others in a circle of the person, a comment every 25 s keeps proxies from closing it.
/// Who listens is checked when it opens, so it ends after <see cref="Longest"/>: the browser and the apps open it again by themselves, and a device that was removed or an account
/// that was switched off meets its 401 then.
/// </summary>
public static class LiveStream
{
    public static readonly TimeSpan Longest = TimeSpan.FromMinutes(10);

    /// <param name="longest">Only for the tests: another time than <see cref="Longest"/>.</param>
    public static async Task RunAsync(HttpContext http, long personId, string tab, TimeSpan? longest = null)
    {
        var live = http.RequestServices.GetRequiredService<LiveService>();
        using var end = CancellationTokenSource.CreateLinkedTokenSource(http.RequestAborted);
        end.CancelAfter(longest ?? Longest);
        var ct = end.Token;
        var gone = http.RequestAborted; // for what is written: a write that is cancelled would break the connection instead of ending the answer
        http.Response.Headers.ContentType = "text/event-stream";
        http.Response.Headers.CacheControl = "no-cache, no-transform";
        http.Response.Headers["X-Accel-Buffering"] = "no";
        http.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
        var (id, reader) = live.Open(personId, tab);
        try
        {
            await http.Response.WriteAsync("retry: 5000\n: open\n\n", gone);
            await http.Response.Body.FlushAsync(gone);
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
                        await http.Response.WriteAsync(message, gone);
                    }

                    wait = reader.WaitToReadAsync(ct).AsTask();
                }
                else
                {
                    await http.Response.WriteAsync(": ping\n\n", gone);
                }

                await http.Response.Body.FlushAsync(gone);
            }
        }
        catch (OperationCanceledException)
        {
            // the window is closed, or the time is over
        }
        finally
        {
            live.Close(personId, id);
        }
    }
}
