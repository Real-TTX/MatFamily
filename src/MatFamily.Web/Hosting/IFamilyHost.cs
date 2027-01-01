namespace MatFamily.Hosting;

/// <summary>How a person reaches MatFamily in a request: a page of a browser, or a device through the API for apps.</summary>
public enum FamilyChannel
{
    Browser = 0,
    Device = 1,
}

/// <summary>
/// Who acts: MatFamily's own picture of the person of a request, made by the host at its edge (the standalone MatFamily from its cookie or the token of a device, MatCloud's
/// adapter from MatCloud's actor). The business layer only ever sees this, never the host's user, actor or <c>HttpContext</c> (MatDesign docs/PRODUCT-MODULES.md section 1a).
/// </summary>
/// <param name="PersonId">The host's account id = the id of the <see cref="Data.Person"/>.</param>
/// <param name="DisplayName">The name of the person.</param>
/// <param name="IsAdmin">An administrator of the host (sees the numbers of the installation, never what is in the circles of others).</param>
/// <param name="Channel">A browser or a device.</param>
/// <param name="DeviceId">The host's id of the device (its live stream is not told about its own changes); null for a browser.</param>
/// <param name="DeviceClient">The app of the device (<c>matfamily-desktop</c>, <c>matfamily-ios</c>); null for a browser.</param>
/// <param name="Language">en or de; empty = the language of the request.</param>
/// <param name="TimeZone">The IANA zone "today" is computed in.</param>
public sealed record FamilyActor(
    long PersonId,
    string DisplayName,
    bool IsAdmin,
    FamilyChannel Channel,
    long? DeviceId,
    string? DeviceClient,
    string Language,
    string TimeZone);

/// <summary>A person as the host knows it: for the names of ids, and whether an account still signs in.</summary>
/// <param name="Id">The host's account id.</param>
/// <param name="DisplayName">The name.</param>
/// <param name="Email">The address of the account, lower case (empty when the host keeps none).</param>
/// <param name="IsActive">Whether the account signs in (and so gets notifications).</param>
public sealed record FamilyPerson(long Id, string DisplayName, string Email, bool IsActive);

/// <summary>What the host found for the text that names a person: the person, or nothing, or why the text cannot name anybody.</summary>
public sealed record FamilyLookup(FamilyPerson? Person, string? Problem = null);

/// <summary>
/// The seam between MatFamily and the one who hosts it: the standalone MatFamily (<c>src/MatFamily</c>) and MatCloud (through <c>MatFamily.CloudModule</c>) implement it once,
/// as a scoped service. MatFamily.Web knows nothing of its host beyond these answers (MatDesign docs/PRODUCT-MODULES.md sections 1 and 1a).
/// </summary>
public interface IFamilyHost
{
    /// <summary>Who acts in this request; null outside a request (background work) and for a request without a signed-in person.</summary>
    FamilyActor? Actor { get; }

    /// <summary>The address MatFamily's pages live under: <c>/</c> in the standalone MatFamily, <c>/Family</c> in MatCloud (the scripts read it from the shell's <c>data-matfamily-base</c>).</summary>
    string BasePath { get; }

    /// <summary>
    /// The address of the person's settings in the host (MatFamily's settings pages lead back there): <c>/Account</c> in the standalone MatFamily. Null when the host has no page
    /// that leads to them: they are in MatFamily's own menu then, and the way back is the start page.
    /// </summary>
    string? SettingsUrl { get; }

    /// <summary>The layout of the host that MatFamily's pages are drawn in (its menu, its bar, its brand).</summary>
    string Layout { get; }

    /// <summary>The connection to the host's PostgreSQL: MatFamily's tables are there in the schema <c>matfamily</c>.</summary>
    string ConnectionString { get; }

    /// <summary>The host's clock.</summary>
    TimeProvider Clock { get; }

    /// <summary>The address the host is reached at from outside (invitations, the calendar address, device sign-ins, the subject of the push); null = the address of the request.</summary>
    Task<string?> PublicUrlAsync(CancellationToken ct = default);

    /// <summary>The address the push services may write to about this installation (an administrator's), for the subject of the push when there is no https address.</summary>
    Task<string?> ContactAsync(CancellationToken ct = default);

    /// <summary>The people of these ids that the host still knows (a gone account is missing).</summary>
    Task<IReadOnlyList<FamilyPerson>> PeopleAsync(IReadOnlyCollection<long> ids, CancellationToken ct = default);

    /// <summary>
    /// The one person somebody names, by exactly what was typed (never a list of all accounts): the standalone MatFamily by the exact address, MatCloud by its exact
    /// sign-in name (or by an address, once MatCloud keeps one). <see cref="FamilyLookup.Person"/> is null when there is no such account; <see cref="FamilyLookup.Problem"/>
    /// is the host's message (in the language of the request) when the text cannot be a name at all (not an address, in the standalone MatFamily).
    /// </summary>
    Task<FamilyLookup> FindPersonAsync(string text, CancellationToken ct = default);

    /// <summary>Why <paramref name="bytes"/> more do not fit into the space of the person (a message for them), or null when they do. A host without such a limit always answers null.</summary>
    Task<string?> StorageProblemAsync(long personId, long bytes, CancellationToken ct = default) => Task.FromResult<string?>(null);

    /// <summary>Whether MatFamily can be opened at the moment. While a host has switched it off (an administrator of MatCloud), nobody gets a notification of it.</summary>
    Task<bool> IsOpenAsync(CancellationToken ct = default) => Task.FromResult(true);
}

public static class FamilyHostExtensions
{
    /// <summary>The breadcrumb of a settings page: the host's settings first, when it has a page that leads here.</summary>
    public static IReadOnlyList<(string Text, string? Url)> SettingsCrumbs(this IFamilyHost host, string settings, string page)
        => host.SettingsUrl is { } url ? [(settings, url), (page, null)] : [(page, null)];
}
