using MatFamily.Data;
using MatFamily.Hosting;
using MatFamily.Services;
using Microsoft.AspNetCore.Antiforgery;
using Microsoft.Net.Http.Headers;

namespace MatFamily.Api;

/// <summary>
/// What the pages need besides themselves (signed in, the cookie of the session): the photos and the stream of changes. Everything a person does goes through the forms of the
/// pages (family.js sends them and takes the new page's regions). And the calendar address, whose key is the only key.
/// </summary>
public static class FamilyApi
{
    public const string FeedPolicy = "matfamily-feed";

    /// <summary>A page of another site cannot send this header (it would need CORS, which this app never allows), so it protects as well as the anti-forgery token does.</summary>
    public const string RequestHeader = "X-MatFamily-Request";

    public static void MapFamilyApi(this IEndpointRouteBuilder routes)
    {
        var where = routes.ServiceProvider.GetRequiredService<FamilyAddresses>();
        var group = routes.MapGroup(where.BrowserApi).RequireAuthorization();

        group.MapGet("/events", (HttpContext http, CurrentPerson me, string? tab) => LiveStream.RunAsync(http, me.RequiredId, tab is { Length: <= 64 } && !tab.StartsWith(LiveService.AppTabPrefix, StringComparison.Ordinal) ? tab : string.Empty));

        group.MapGet("/photos/{id:long}", async (long id, HttpContext http, CurrentPerson me, PhotoService photos) => await PhotoAsync(http, photos, me.RequiredId, id) ?? Results.NotFound());

        routes.MapGet(where.Feed + "/{token:guid}.ics", async (Guid token, HttpContext http, FeedService feed, IFamilyHost host) =>
        {
            http.Response.Headers.CacheControl = "no-store";
            http.Response.Headers["X-Robots-Tag"] = "noindex";
            return await feed.WriteAsync(token, DateOnly.FromDateTime(host.Clock.GetUtcNow().UtcDateTime), http.RequestAborted) is { } text
                ? Results.Text(text, "text/calendar", System.Text.Encoding.UTF8)
                : Results.NotFound();
        }).AllowAnonymous().RequireRateLimiting(FeedPolicy);
    }

    /// <summary>A photo never changes, so its id is its version: the browser keeps it, but asks every time whether the person may (still) see it, and gets 304 instead of the picture.</summary>
    internal static async Task<IResult?> PhotoAsync(HttpContext http, PhotoService photos, long personId, long id)
    {
        if (await photos.ReadAsync(personId, id, http.RequestAborted) is not { Content: { } content } photo)
        {
            return null;
        }

        http.Response.Headers.CacheControl = "private, no-cache";
        http.Response.Headers["X-Content-Type-Options"] = "nosniff";
        http.Response.Headers.ContentSecurityPolicy = "default-src 'none'; sandbox";
        return Results.Bytes(content.Bytes, photo.ContentType, entityTag: new EntityTagHeaderValue($"\"photo-{id}\""));
    }

    /// <summary>Lets a change of a script through: with the header of the scripts, or with the anti-forgery token of the page.</summary>
    internal static async ValueTask<object?> GuardAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        if (http.Request.Headers[RequestHeader] != "1")
        {
            try
            {
                await http.RequestServices.GetRequiredService<IAntiforgery>().ValidateRequestAsync(http);
            }
            catch (AntiforgeryValidationException)
            {
                return Results.BadRequest();
            }
        }

        return await next(context);
    }
}
