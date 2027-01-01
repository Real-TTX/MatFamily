using MatFamily.Data;
using MatFamily.Hosting;
using Microsoft.EntityFrameworkCore;

namespace MatFamily.Services;

/// <summary>What MatFamily's housekeeping removed.</summary>
/// <param name="People">The people the host no longer knows.</param>
public sealed record FamilyCleanUp(int Circles, int Records, int People);

/// <summary>
/// MatFamily's housekeeping, run by the host every few hours: what was deleted more than 30 days ago goes for good, invitations that ended, and what was left of an account
/// that is gone.
/// </summary>
public sealed class FamilyHousekeeping(MatFamilyDb db, IFamilyHost host, PersonDataService data, ILogger<FamilyHousekeeping> logger)
{
    public async Task<FamilyCleanUp> CleanUpAsync(DateTime now, CancellationToken ct = default)
    {
        var limit = now.AddDays(-30);
        // a circle takes everything in it along
        var circles = await db.Circles.IgnoreQueryFilters().Where(c => c.UpdateState == SoftEntity.Deleted && c.UpdateDate < limit).ExecuteDeleteAsync(ct);
        var records = await Old(db.Items) + await Old(db.Lists) + await Old(db.Events) + await Old(db.Meals) + await Old(db.Comments) + await Old(db.Posts);
        // the photo of a recipe goes with it (KitchenService.DeleteAsync); this is for those that were deleted before it did
        await db.Photos.IgnoreQueryFilters().Where(p => db.Recipes.IgnoreQueryFilters().Any(r => r.PhotoId == p.Id && r.UpdateState == SoftEntity.Deleted)).ExecuteDeleteAsync(ct);
        records += await Old(db.Recipes);
        await db.Invites.IgnoreQueryFilters().Where(i => i.ExpiresDate < limit).ExecuteDeleteAsync(ct);
        return new FamilyCleanUp(circles, records, await EraseGoneAsync(now, ct));

        Task<int> Old<T>(IQueryable<T> set)
            where T : SoftEntity
            => set.IgnoreQueryFilters().Where(x => x.UpdateState == SoftEntity.Deleted && x.UpdateDate < limit).ExecuteDeleteAsync(ct);
    }

    /// <summary>
    /// The host erases a person with their account (<see cref="PersonDataService.EraseAsync"/>). One it no longer knows is left over: a MatCloud from before the module deleted
    /// the account, or a request made the person again while it went. A host that knows nobody at all is taken for a mistake, and a person of today for an account that is just
    /// being made.
    /// </summary>
    private async Task<int> EraseGoneAsync(DateTime now, CancellationToken ct)
    {
        var limit = now.AddDays(-1);
        var people = await db.People.AsNoTracking().Select(p => new { p.Id, p.CreateDate }).ToListAsync(ct);
        var known = (await host.PeopleAsync([.. people.Select(p => p.Id)], ct)).Select(p => p.Id).ToHashSet();
        if (known.Count == 0)
        {
            return 0;
        }

        var gone = people.Where(p => p.CreateDate < limit && !known.Contains(p.Id)).Select(p => p.Id).ToList();
        foreach (var id in gone)
        {
            db.ChangeTracker.Clear();
            await data.EraseAsync(id, ct);
            logger.LogInformation("The data of person {Person} is erased: the account is gone.", id);
        }

        return gone.Count;
    }
}
