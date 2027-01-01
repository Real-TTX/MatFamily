using MatCloud.Modules;
using MatFamily.Hosting;

namespace MatFamily.CloudModule;

/// <summary>
/// MatCloud as MatFamily's host (<see cref="IFamilyHost"/>): the translation at the edge (MatDesign docs/PRODUCT-MODULES.md section 1a). MatCloud's <see cref="Actor"/>
/// becomes MatFamily's <see cref="FamilyActor"/> (the account id is the person id), its layout draws the pages under <c>/Family</c>, its database carries the schema
/// <c>matfamily</c>, its plans say how much room there is for photos.
/// </summary>
public sealed class CloudFamilyHost(ICloudAccounts accounts, IModuleShell shell, IModuleDatabase database, ICloudStorage storage, ICloudAppSwitch apps, IHttpContextAccessor http) : IFamilyHost
{
    private CloudAccount? _account;

    /// <summary>
    /// Who acts. A device's language is left open: MatCloud keeps none per account, so the app is answered in the one it asks for (Accept-Language). The pages speak the
    /// language of the host.
    /// </summary>
    public FamilyActor? Actor => accounts.Current is { } actor
        ? new FamilyActor(
            actor.UserId,
            _account?.Id == actor.UserId ? _account.DisplayName : string.Empty,
            actor.IsAdmin,
            actor.DeviceId is null ? FamilyChannel.Browser : FamilyChannel.Device,
            actor.DeviceId,
            actor.DeviceName,
            actor.DeviceId is null ? shell.Language : string.Empty,
            shell.TimeZone.Id)
        : null;

    /// <summary>Reads the account of the request (its name is needed when a circle is made or joined): <see cref="FamilyEdge"/> calls it before MatFamily does anything.</summary>
    public async Task<FamilyPerson?> ArriveAsync(CancellationToken ct)
    {
        _account = accounts.Current is { } actor ? await accounts.FindAsync(actor.UserId, ct) : null;
        return _account is null ? null : Person(_account);
    }

    public string BasePath => FamilyModule.HomePath;

    public string Layout => shell.Layout;

    /// <summary>None: the settings of MatFamily are in its own menu, MatCloud's page of the account does not lead to them.</summary>
    public string? SettingsUrl => null;

    public string ConnectionString => database.ConnectionString;

    public TimeProvider Clock => TimeProvider.System;

    public Task<string?> PublicUrlAsync(CancellationToken ct = default) => shell.PublicUrlAsync(http.HttpContext, ct);

    /// <summary>MatCloud names no address of an administrator; its public address is the contact of the push services.</summary>
    public Task<string?> ContactAsync(CancellationToken ct = default) => Task.FromResult<string?>(null);

    public async Task<IReadOnlyList<FamilyPerson>> PeopleAsync(IReadOnlyCollection<long> ids, CancellationToken ct = default)
        => [.. (await accounts.FindManyAsync(ids, ct)).Values.Select(Person)];

    public async Task<FamilyLookup> FindPersonAsync(string text, CancellationToken ct = default)
        => new(await accounts.FindToShareWithAsync(text ?? string.Empty, ct) is { } account ? Person(account) : null);

    public Task<string?> StorageProblemAsync(long personId, long bytes, CancellationToken ct = default) => storage.ProblemAsync(personId, bytes, ct);

    public Task<bool> IsOpenAsync(CancellationToken ct = default) => apps.IsEnabledAsync(FamilyModule.Id, ct);

    private static FamilyPerson Person(CloudAccount account) => new(account.Id, account.DisplayName, account.SignInName, account.IsActive);
}
