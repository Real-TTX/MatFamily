using MatFamily.Data;
using MatFamily.Hosting;
using Microsoft.EntityFrameworkCore;

namespace MatFamily.Services;

/// <summary>What a person gets notifications for.</summary>
public sealed record NotifyInput(bool Reminders, bool Board, TimeOnly? DigestTime);

/// <summary>
/// The people of MatFamily: a <see cref="Person"/> per account of the host, with the same id. The host calls <see cref="EnsureAsync"/> when an account comes (the standalone
/// MatFamily at the registration and at every sign-in).
/// </summary>
public sealed class PeopleService(MatFamilyDb db)
{
    /// <summary>
    /// The person of an account of the host: made at the first time (with <paramref name="timeZone"/> and <paramref name="language"/>), else its name and address follow
    /// the host's. Answers the person.
    /// The first requests of an account may come side by side (an app asks several things at once): whoever is second finds the person of the first.
    /// </summary>
    public async Task<Person> EnsureAsync(FamilyPerson account, string? timeZone = null, string? language = null, CancellationToken ct = default)
    {
        try
        {
            return await EnsureOnceAsync(account, timeZone, language, ct);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            return await EnsureOnceAsync(account, timeZone, language, ct);
        }
    }

    private async Task<Person> EnsureOnceAsync(FamilyPerson account, string? timeZone, string? language, CancellationToken ct)
    {
        var person = await db.People.FirstOrDefaultAsync(p => p.Id == account.Id, ct);
        if (person is null)
        {
            person = new Person
            {
                Id = account.Id,
                TimeZone = string.IsNullOrWhiteSpace(timeZone) ? "Europe/Berlin" : timeZone,
                Language = language ?? string.Empty,
                CreateUserId = account.Id,
            };
            db.People.Add(person);
        }

        person.DisplayName = account.DisplayName;
        person.Email = account.Email;
        await db.SaveChangesAsync(ct);
        return person;
    }

    /// <summary>What the person says about themselves; a language MatFamily does not speak is the browser's.</summary>
    public async Task SaveProfileAsync(long id, string displayName, string? language, string timeZone, CancellationToken ct = default)
    {
        if (await FindAsync(id, ct) is { } person)
        {
            var name = displayName.Trim();
            person.DisplayName = name.Length > 120 ? name[..120] : name;
            person.Language = language is not null && Localization.Languages.IsSupported(language) ? Localization.Languages.Normalize(language) : string.Empty;
            person.TimeZone = timeZone;
            await db.SaveChangesAsync(ct);
        }
    }

    public Task<int> SaveLanguageAsync(long id, string language, CancellationToken ct = default)
        => db.People.Where(p => p.Id == id).ExecuteUpdateAsync(s => s.SetProperty(p => p.Language, language), ct);

    public Task<Person?> FindAsync(long id, CancellationToken ct = default) => db.People.FirstOrDefaultAsync(p => p.Id == id, ct);

    public Task<List<PushDevice>> DevicesAsync(long id, CancellationToken ct = default)
        => db.PushDevices.AsNoTracking().Where(d => d.UserId == id).OrderByDescending(d => d.CreateDate).ToListAsync(ct);

    public Task<int> RemoveDeviceAsync(long id, long deviceId, CancellationToken ct = default)
        => db.PushDevices.Where(d => d.UserId == id && d.Id == deviceId).ExecuteDeleteAsync(ct);

    public async Task SaveNotifyAsync(long id, NotifyInput input, CancellationToken ct = default)
    {
        if (await FindAsync(id, ct) is { } person)
        {
            person.NotifyReminders = input.Reminders;
            person.NotifyBoard = input.Board;
            if (person.DigestTime != input.DigestTime)
            {
                person.LastDigestDate = null; // a new time: today's overview may still come
            }

            person.DigestTime = input.DigestTime;
            await db.SaveChangesAsync(ct);
        }
    }
}
