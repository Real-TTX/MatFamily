using MatFamily.Hosting;

namespace MatFamily.Services;

/// <summary>
/// The person of the request as MatFamily's pages and endpoints use it: the <see cref="FamilyActor"/> the host made at its edge (<see cref="IFamilyHost.Actor"/>).
/// Background work has none (<see cref="Id"/> is <c>null</c>).
/// </summary>
public sealed class CurrentPerson(IFamilyHost host)
{
    private FamilyActor? _actor;
    private bool _read;

    public FamilyActor? Actor
    {
        get
        {
            if (!_read)
            {
                _actor = host.Actor;
                _read = true;
            }

            return _actor;
        }
    }

    public bool IsAuthenticated => Actor is not null;

    /// <summary>The device of the API for apps this request came from; null for a page or background work.</summary>
    public long? AppDeviceId => Actor is { Channel: FamilyChannel.Device } a ? a.DeviceId : null;

    /// <summary>The app of that device (<c>matfamily-ios</c>, <c>matfamily-desktop</c>).</summary>
    public string? AppDeviceClient => Actor is { Channel: FamilyChannel.Device } a ? a.DeviceClient : null;

    /// <summary>The window or device that makes the changes of this request (LiveService does not tell it about them): the header of a page's script, or the device.</summary>
    public string? Tab
    {
        get => AppDeviceTab ?? field;
        set;
    }

    /// <summary>The live stream of that device.</summary>
    public string? AppDeviceTab => AppDeviceId is { } id ? LiveService.AppTabPrefix + id.ToString(System.Globalization.CultureInfo.InvariantCulture) : null;

    public long? Id => Actor?.PersonId;

    /// <summary>The id of the signed-in person; throws when there is none (only call it behind the sign-in).</summary>
    public long RequiredId => Actor?.PersonId ?? throw new InvalidOperationException("No signed-in person.");

    public bool IsAdmin => Actor?.IsAdmin == true;

    public string DisplayName => Actor?.DisplayName ?? string.Empty;

    public string Language => Actor?.Language ?? string.Empty;

    public string TimeZone => Actor?.TimeZone ?? "Europe/Berlin";

    public DateOnly Today => Dates.Today(TimeZone);

    /// <summary>The time it is in the zone of the person.</summary>
    public TimeOnly Now => Dates.Now(TimeZone);
}
