using System.Globalization;
using MatFamily.Data;
using MatFamily.Domain.Calendar;
using MatFamily.Domain.Shopping;
using Microsoft.EntityFrameworkCore;

namespace MatFamily.Services;

/// <summary>A list in the overview.</summary>
public sealed record ListInfo(long Id, string Name, ListKind Kind, string Color, int Open, int Done);

/// <summary>What a form or an app says about an entry of a list.</summary>
public sealed record ItemInput(string? Text, string? Quantity, Aisle? Aisle, string? Notes, long? AssigneeId, DateOnly? DueDate, TimeOnly? DueTime, Repeat? Repeat);

/// <summary>
/// The shared lists. An entry of a shopping list is read from one line ("2 l Milch": the amount apart, the group of the shop from the words); a task may repeat: checking it
/// off moves it to its next date.
/// </summary>
public sealed class ListService(MatFamilyDb db)
{
    public const int MaxLists = 100;
    public const int MaxItems = 1000;

    public Task<List<ListInfo>> ListsAsync(FamilyContext family, CancellationToken ct = default)
        => db.Lists.AsNoTracking().Where(l => l.CircleId == family.CircleId).OrderBy(l => l.SortOrder).ThenBy(l => l.Id)
            .Select(l => new ListInfo(l.Id, l.Name, l.Kind, l.Color, l.Items.Count(i => !i.IsDone), l.Items.Count(i => i.IsDone)))
            .ToListAsync(ct);

    public Task<FamilyList?> FindAsync(FamilyContext family, long id, CancellationToken ct = default)
        => db.Lists.FirstOrDefaultAsync(l => l.Id == id && l.CircleId == family.CircleId, ct);

    /// <summary>The entries: the open ones in their order (shopping: by the way through the shop), then the done ones, the newest first.</summary>
    public async Task<List<ListItem>> ItemsAsync(FamilyContext family, FamilyList list, CancellationToken ct = default)
    {
        var items = await db.Items.AsNoTracking().Where(i => i.ListId == list.Id && i.CircleId == family.CircleId).ToListAsync(ct);
        var open = items.Where(i => !i.IsDone);
        open = list.Kind switch
        {
            ListKind.Shopping => open.OrderBy(i => AisleOrder(i.Aisle)).ThenBy(i => i.SortOrder).ThenBy(i => i.Id),
            ListKind.Tasks => open.OrderBy(i => i.DueDate is null).ThenBy(i => i.DueDate).ThenBy(i => i.DueTime is null).ThenBy(i => i.DueTime).ThenBy(i => i.SortOrder).ThenBy(i => i.Id),
            _ => open.OrderBy(i => i.SortOrder).ThenBy(i => i.Id),
        };
        return [.. open, .. items.Where(i => i.IsDone).OrderByDescending(i => i.DoneDate)];
    }

    public static int AisleOrder(int aisle)
    {
        for (var i = 0; i < Aisles.InOrder.Count; i++)
        {
            if ((int)Aisles.InOrder[i] == aisle)
            {
                return i;
            }
        }

        return Aisles.InOrder.Count;
    }

    /// <summary>The open tasks with a date up to <paramref name="to"/> (also the late ones): everybody's, or only those of one member and of nobody.</summary>
    public Task<List<ListItem>> DueAsync(FamilyContext family, DateOnly to, long? memberId = null, CancellationToken ct = default)
        => db.Items.AsNoTracking().Include(i => i.List)
            .Where(i => i.CircleId == family.CircleId && !i.IsDone && i.DueDate != null && i.DueDate <= to && i.List!.UpdateState != SoftEntity.Deleted
                        && (memberId == null || i.AssigneeId == null || i.AssigneeId == memberId))
            .OrderBy(i => i.DueDate).ThenBy(i => i.DueTime == null).ThenBy(i => i.DueTime).ThenBy(i => i.Id)
            .ToListAsync(ct);

    public async Task<Outcome<FamilyList>> SaveListAsync(FamilyContext family, long? id, string? name, ListKind kind, string? color, CancellationToken ct = default)
    {
        if (!family.CanEdit)
        {
            return Problems.Denied;
        }

        var text = (name ?? string.Empty).Trim();
        if (CircleService.Check("Name", text, 80) is { } problem)
        {
            return problem;
        }

        if (!Enum.IsDefined(kind))
        {
            return Problems.At("Kind", "Problem.Choice");
        }

        FamilyList? list;
        if (id is { } known)
        {
            list = await FindAsync(family, known, ct);
            if (list is null)
            {
                return Problems.Missing;
            }
        }
        else
        {
            var orders = await db.Lists.Where(l => l.CircleId == family.CircleId).Select(l => l.SortOrder).ToListAsync(ct);
            if (orders.Count >= MaxLists)
            {
                return Problems.At("Name", "Lists.TooMany", MaxLists);
            }

            list = new FamilyList { CircleId = family.CircleId, SortOrder = orders.DefaultIfEmpty().Max() + 1 };
            db.Lists.Add(list);
        }

        list.Name = text;
        list.Kind = kind;
        list.Color = Palette.Normalize(color);
        await db.SaveChangesAsync(ct);
        return list;
    }

    public async Task<Problem?> DeleteListAsync(FamilyContext family, long id, CancellationToken ct = default)
    {
        if (await FindAsync(family, id, ct) is not { } list)
        {
            return Problems.Missing;
        }

        if (!family.CanDelete(list))
        {
            return Problems.Denied;
        }

        db.Lists.Remove(list);
        await db.SaveChangesAsync(ct);
        return null;
    }

    /// <summary>
    /// Adds what was typed: one entry per line. In a shopping list an open entry of the same thing in the same unit is raised ("1 l Milch" + "2 l Milch"), so nothing stands
    /// there twice.
    /// </summary>
    public async Task<Outcome<List<ListItem>>> AddAsync(FamilyContext family, long listId, string? text, CancellationToken ct = default)
    {
        if (await FindAsync(family, listId, ct) is not { } list)
        {
            return Problems.Missing;
        }

        if (!family.CanEdit)
        {
            return Problems.Denied;
        }

        var lines = (text ?? string.Empty).Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToList();
        if (lines.Count == 0)
        {
            return Problems.At("Text", "Problem.Required");
        }

        if (lines.Any(l => l.Length > 300))
        {
            return Problems.At("Text", "Problem.TooLong", 300);
        }

        var all = await db.Items.Where(i => i.ListId == listId).ToListAsync(ct);
        if (all.Count + lines.Count > MaxItems)
        {
            return Problems.At("Text", "Lists.TooManyItems", MaxItems);
        }

        var order = all.Select(i => i.SortOrder).DefaultIfEmpty().Max();
        var added = list.Kind == ListKind.Shopping
            ? AddShopping(list, all, lines.Select(Amounts.Read), order)
            : [.. lines.Select(l => new ListItem { CircleId = list.CircleId, ListId = list.Id, Text = l, SortOrder = ++order })];
        db.Items.AddRange(added.Where(i => i.Id == 0));
        await db.SaveChangesAsync(ct);
        return added;
    }

    /// <summary>Puts amounts (what was typed, or the ingredients of recipes) into a shopping list; answers the entries that are new or were raised.</summary>
    internal static List<ListItem> AddShopping(FamilyList list, List<ListItem> all, IEnumerable<Amount> amounts, int order)
    {
        var touched = new List<ListItem>();
        foreach (var amount in Amounts.Sum(amounts))
        {
            var same = all.Where(i => !i.IsDone).Select(i => (Item: i, Amount: Amounts.Read((i.Quantity + " " + i.Text).Trim())))
                .FirstOrDefault(x => Amounts.CanAdd(x.Amount, amount));
            if (same.Item is { } known)
            {
                known.Quantity = Quantity(Amounts.Add(same.Amount, amount));
                touched.Add(known);
                continue;
            }

            // what the family bought before keeps the group somebody chose for it
            var before = all.Where(i => i.IsDone && i.Text.Equals(amount.Name, StringComparison.CurrentCultureIgnoreCase)).MaxBy(i => i.DoneDate);
            var item = new ListItem
            {
                CircleId = list.CircleId,
                ListId = list.Id,
                Text = amount.Name,
                Quantity = Quantity(amount),
                Aisle = before?.Aisle ?? (int)Aisles.Of(amount.Name),
                SortOrder = ++order,
            };
            all.Add(item);
            touched.Add(item);
        }

        return touched;
    }

    private static string? Quantity(Amount amount) => CalendarService.Blank(amount.Quantity(CultureInfo.CurrentUICulture));

    public Task<ListItem?> FindItemAsync(FamilyContext family, long id, CancellationToken ct = default)
        => db.Items.Include(i => i.List).FirstOrDefaultAsync(i => i.Id == id && i.CircleId == family.CircleId && i.List!.UpdateState != SoftEntity.Deleted, ct);

    public async Task<Outcome<ListItem>> UpdateItemAsync(FamilyContext family, long id, ItemInput input, CancellationToken ct = default)
    {
        if (await FindItemAsync(family, id, ct) is not { } item)
        {
            return Problems.Missing;
        }

        if (!family.CanEdit)
        {
            return Problems.Denied;
        }

        var text = (input.Text ?? string.Empty).Trim();
        if (CircleService.Check("Text", text, 300) is { } problem)
        {
            return problem;
        }

        if (input.Quantity?.Trim().Length > 40)
        {
            return Problems.At("Quantity", "Problem.TooLong", 40);
        }

        if (input.Notes?.Length > 2000)
        {
            return Problems.At("Notes", "Problem.TooLong", 2000);
        }

        if (input.DueDate is null && (input.DueTime is not null || input.Repeat is not null))
        {
            return Problems.At("DueDate", "Lists.DateFirst");
        }

        if (input.AssigneeId is not null && family.Member(input.AssigneeId) is null)
        {
            return Problems.At("AssigneeId", "Problem.Choice");
        }

        var rule = input.Repeat?.ToRule();
        if (rule is null)
        {
            item.RuleStart = null;
        }
        else if (rule != item.Rule || item.DueDate != input.DueDate)
        {
            item.RuleStart = input.DueDate; // the rule counts from the date somebody set
        }

        item.Text = text;
        item.Quantity = CalendarService.Blank(input.Quantity);
        item.Aisle = (int)(input.Aisle ?? (Aisle)item.Aisle);
        item.Notes = CalendarService.Blank(input.Notes);
        item.AssigneeId = input.AssigneeId;
        item.DueDate = input.DueDate;
        item.DueTime = input.DueTime;
        item.Rule = rule;
        await db.SaveChangesAsync(ct);
        return item;
    }

    /// <summary>Checks an entry off or takes it back. A task that repeats stays open and moves to its next date (not before today); after its last one it is done.</summary>
    public async Task<Outcome<ListItem>> CheckAsync(FamilyContext family, long id, bool done, DateOnly today, CancellationToken ct = default)
    {
        if (await FindItemAsync(family, id, ct) is not { } item)
        {
            return Problems.Missing;
        }

        if (!family.CanEdit)
        {
            return Problems.Denied;
        }

        if (done && Repeat.Parse(item.Rule) is { } rule && item.DueDate is { } due)
        {
            var after = due >= today ? due : today.AddDays(-1);
            if (rule.Next(item.RuleStart ?? due, after) is { } next)
            {
                item.DueDate = next;
                await db.SaveChangesAsync(ct);
                return item;
            }
        }

        if (item.IsDone != done)
        {
            item.IsDone = done;
            item.DoneDate = done ? DateTime.UtcNow : null;
            item.DoneById = done ? family.Me.Id : null;
            await db.SaveChangesAsync(ct);
        }

        return item;
    }

    public async Task<Problem?> DeleteItemAsync(FamilyContext family, long id, CancellationToken ct = default)
    {
        if (await FindItemAsync(family, id, ct) is not { } item)
        {
            return Problems.Missing;
        }

        // the entry of a shopping list is everybody's; a child deletes only its own tasks
        if (!family.CanEdit || (item.List!.Kind != ListKind.Shopping && !family.CanDelete(item)))
        {
            return Problems.Denied;
        }

        db.Items.Remove(item);
        await db.SaveChangesAsync(ct);
        return null;
    }

    /// <summary>Removes the done entries; answers how many.</summary>
    public async Task<Outcome<int>> ClearDoneAsync(FamilyContext family, long listId, CancellationToken ct = default)
    {
        if (await FindAsync(family, listId, ct) is null)
        {
            return Problems.Missing;
        }

        if (!family.CanEdit)
        {
            return Problems.Denied;
        }

        var done = await db.Items.Where(i => i.ListId == listId && i.IsDone).ToListAsync(ct);
        db.Items.RemoveRange(done);
        await db.SaveChangesAsync(ct);
        return done.Count;
    }
}
