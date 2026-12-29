using MatFamily.Data;
using Microsoft.EntityFrameworkCore;

namespace MatFamily.Services;

/// <summary>What MatFamily's housekeeping removed.</summary>
public sealed record FamilyCleanUp(int Circles, int Records);

/// <summary>MatFamily's housekeeping, run by the host every hour: what was deleted more than 30 days ago goes for good, and invitations that ended.</summary>
public sealed class FamilyHousekeeping(MatFamilyDb db)
{
    public async Task<FamilyCleanUp> CleanUpAsync(DateTime now, CancellationToken ct = default)
    {
        var limit = now.AddDays(-30);
        // a circle takes everything in it along
        var circles = await db.Circles.IgnoreQueryFilters().Where(c => c.UpdateState == SoftEntity.Deleted && c.UpdateDate < limit).ExecuteDeleteAsync(ct);
        var records = await Old(db.Items) + await Old(db.Lists) + await Old(db.Events) + await Old(db.Meals) + await Old(db.Comments) + await Old(db.Posts);
        var recipePhotos = await db.Recipes.IgnoreQueryFilters().Where(r => r.UpdateState == SoftEntity.Deleted && r.UpdateDate < limit && r.PhotoId != null).Select(r => r.PhotoId!.Value).ToListAsync(ct);
        records += await Old(db.Recipes);
        await db.Photos.IgnoreQueryFilters().Where(p => recipePhotos.Contains(p.Id)).ExecuteDeleteAsync(ct);
        await db.Invites.IgnoreQueryFilters().Where(i => i.ExpiresDate < limit).ExecuteDeleteAsync(ct);
        return new FamilyCleanUp(circles, records);

        Task<int> Old<T>(IQueryable<T> set)
            where T : SoftEntity
            => set.IgnoreQueryFilters().Where(x => x.UpdateState == SoftEntity.Deleted && x.UpdateDate < limit).ExecuteDeleteAsync(ct);
    }
}
