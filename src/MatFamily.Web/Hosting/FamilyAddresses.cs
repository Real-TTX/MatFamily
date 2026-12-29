namespace MatFamily.Hosting;

/// <summary>Where the host maps MatFamily's endpoints (the defaults are the standalone MatFamily's). The pages' scripts read the address of the browser API from the shell (<c>data-matfamily-api</c>).</summary>
public sealed class FamilyAddresses
{
    /// <summary>The API of MatFamily's own pages (cookie, anti-forgery): <c>/api/app</c>.</summary>
    public string BrowserApi { get; set; } = "/api/app";

    /// <summary>The API for apps (iOS and desktop, docs/APP-API.md): <c>/api/apps/v1</c>.</summary>
    public string AppApi { get; set; } = "/api/apps/v1";

    /// <summary>The calendar address, followed by the key of the member and <c>.ics</c>: <c>/calendar</c>.</summary>
    public string Feed { get; set; } = "/calendar/feed";

    /// <summary>
    /// The service worker that shows MatFamily's notifications, when the host's own does not: it is registered for MatFamily's pages only (the base path). Null in the
    /// standalone MatFamily: its one worker does it.
    /// </summary>
    public string? Worker { get; set; }
}
