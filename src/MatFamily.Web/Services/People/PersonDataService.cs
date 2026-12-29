using System.Text.Json;
using System.Text.Json.Serialization;
using MatFamily.Data;
using Microsoft.EntityFrameworkCore;

namespace MatFamily.Services;

/// <summary>
/// MatFamily's data of a person under the GDPR: the export of everything MatFamily keeps about them (Art. 15 and 20) and its erasure (Art. 17). The host adds its own part
/// (the account, its sessions and connected apps).
/// <para>
/// The export holds the person's settings, and per circle: the member, the events, entries, recipes and meals the person made, the events and tasks that are theirs, and their
/// posts and comments (photos by name of their id: each is downloaded on the pin board). No secret: no key of the calendar address, of an invitation or of a device.
/// </para>
/// <para>
/// The erasure deletes for good: the person, their member in every circle with their posts, photos, comments and likes, and their private events. What the family shares
/// (events, lists, recipes, meals) stays with the family without their name. A circle keeps an administrator (the member who is in it longest becomes one); a circle
/// without another account goes with everything in it.
/// </para>
/// </summary>
public sealed class PersonDataService(MatFamilyDb db)
{
    /// <summary>The JSON of the export (the host writes its part with the same).</summary>
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>MatFamily's part of the export: the person (null when MatFamily has none) and the parts in their order (camelCase names).</summary>
    public async Task<PersonExport> ExportAsync(long userId, CancellationToken ct = default)
    {
        var person = await db.People.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, ct);
        var members = await db.Members.IgnoreQueryFilters().AsNoTracking().Include(m => m.Circle).Where(m => m.PersonId == userId).OrderBy(m => m.CreateDate).ToListAsync(ct);
        var circles = new List<object>();
        foreach (var m in members)
        {
            bool? Gone(SoftEntity e) => e.UpdateState == SoftEntity.Deleted ? true : null;
            var c = m.CircleId;
            var events = await db.Events.IgnoreQueryFilters().AsNoTracking().Where(e => e.CircleId == c && (e.CreateUserId == userId || e.Members.Any(x => x.MemberId == m.Id))).OrderBy(e => e.StartDate).ToListAsync(ct);
            var items = await db.Items.IgnoreQueryFilters().AsNoTracking().Include(i => i.List).Where(i => i.CircleId == c && (i.CreateUserId == userId || i.AssigneeId == m.Id)).OrderBy(i => i.Id).ToListAsync(ct);
            var recipes = await db.Recipes.IgnoreQueryFilters().AsNoTracking().Where(r => r.CircleId == c && r.CreateUserId == userId).OrderBy(r => r.Name).ToListAsync(ct);
            var meals = await db.Meals.IgnoreQueryFilters().AsNoTracking().Include(x => x.Recipe).Where(x => x.CircleId == c && x.CreateUserId == userId).OrderBy(x => x.Date).ToListAsync(ct);
            var posts = await db.Posts.IgnoreQueryFilters().AsNoTracking().Include(p => p.Photos).Where(p => p.AuthorId == m.Id).OrderBy(p => p.Id).ToListAsync(ct);
            var comments = await db.Comments.IgnoreQueryFilters().AsNoTracking().Where(x => x.AuthorId == m.Id).OrderBy(x => x.Id).ToListAsync(ct);
            circles.Add(new
            {
                Circle = m.Circle?.Name,
                Member = new { m.Name, m.Color, m.Role, m.Birthday, Joined = m.CreateDate, Left = Gone(m) },
                Events = events.Select(e => new { e.Title, e.StartDate, e.StartTime, e.EndDate, e.EndTime, e.Location, e.Notes, e.Rule, e.IsPrivate, MadeByYou = e.CreateUserId == userId, Deleted = Gone(e) }),
                Entries = items.Select(i => new { List = i.List?.Name, i.Text, i.Quantity, i.Notes, i.DueDate, i.DueTime, i.Rule, i.IsDone, i.DoneDate, AssignedToYou = i.AssigneeId == m.Id, Deleted = Gone(i) }),
                Recipes = recipes.Select(r => new { r.Name, r.Ingredients, r.Steps, r.Servings, r.Minutes, r.SourceUrl, Deleted = Gone(r) }),
                Meals = meals.Select(x => new { x.Date, x.Kind, Text = x.Recipe?.Name ?? x.Text, Deleted = Gone(x) }),
                Posts = posts.Select(p => new { p.Text, p.CreateDate, Photos = p.Photos.Select(f => new { f.Id, f.Width, f.Height, f.Size }), Deleted = Gone(p) }),
                Comments = comments.Select(x => new { x.PostId, x.Text, x.CreateDate, Deleted = Gone(x) }),
            });
        }

        return new PersonExport(person,
        [
            new("circles", circles),
            new("notificationDevices", await db.PushDevices.AsNoTracking().Where(d => d.UserId == userId).Select(d => new { d.Name, d.Language, d.CreateDate, d.LastSentDate }).ToListAsync(ct)),
        ]);
    }

    /// <summary>Erases MatFamily's data of the person for good (see the class). The host checks who may, and removes its account after it.</summary>
    public async Task EraseAsync(long userId, CancellationToken ct = default)
    {
        await using var tx = await db.Database.BeginTransactionAsync(ct);
        var mine = await db.Members.IgnoreQueryFilters().AsNoTracking().Where(m => m.PersonId == userId).Select(m => new { m.Id, m.CircleId }).ToListAsync(ct);
        foreach (var circleId in mine.Select(m => m.CircleId).Distinct())
        {
            var others = await db.Members.Where(m => m.CircleId == circleId && m.PersonId != null && m.PersonId != userId).OrderBy(m => m.Role).ThenBy(m => m.Id).ToListAsync(ct);
            if (others.Count == 0)
            {
                await db.Circles.IgnoreQueryFilters().Where(c => c.Id == circleId).ExecuteDeleteAsync(ct);
                continue;
            }

            if (others.All(m => m.Role != MemberRole.Admin))
            {
                others[0].Role = MemberRole.Admin; // an adult before a child before a guest
            }

            await db.Events.IgnoreQueryFilters().Where(e => e.CircleId == circleId && e.IsPrivate && e.CreateUserId == userId).ExecuteDeleteAsync(ct);
        }

        await db.SaveChangesAsync(ct);
        var ids = mine.Select(m => m.Id).ToList();
        await db.Members.IgnoreQueryFilters().Where(m => ids.Contains(m.Id)).ExecuteDeleteAsync(ct); // with posts, photos, comments, likes; tasks go to nobody
        await db.People.Where(p => p.Id == userId).ExecuteDeleteAsync(ct); // with the devices for notifications
        await tx.CommitAsync(ct);
    }
}

/// <summary>MatFamily's part of an export: the person (its settings; null when MatFamily has none) and the parts after it, in their order, with camelCase names.</summary>
public sealed record PersonExport(Person? Person, IReadOnlyList<KeyValuePair<string, object?>> Parts);
