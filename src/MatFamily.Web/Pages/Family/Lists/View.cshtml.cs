using System.Globalization;
using MatFamily.Data;
using MatFamily.Domain.Shopping;
using MatFamily.Services;
using Microsoft.AspNetCore.Mvc;

namespace MatFamily.Pages.Lists;

/// <summary>Entries under one heading: a group of the shop, or none.</summary>
public sealed record ItemGroup(string? Name, IReadOnlyList<ListItem> Items);

/// <summary>A list: a line to add things with, what is open (a shopping list in the order of the shop), and what is done.</summary>
public sealed class ViewModel(ListService lists) : FamilyPageModel
{
    public FamilyList List { get; private set; } = null!;

    public List<ItemGroup> Open { get; private set; } = [];

    public List<ListItem> Done { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync(long id)
    {
        if (await lists.FindAsync(Family, id, HttpContext.RequestAborted) is not { } list)
        {
            return NotFound();
        }

        List = list;
        var items = await lists.ItemsAsync(Family, list, HttpContext.RequestAborted);
        Done = [.. items.Where(i => i.IsDone)];
        var open = items.Where(i => !i.IsDone);
        Open = list.Kind == ListKind.Shopping
            ? [.. open.GroupBy(i => i.Aisle).OrderBy(g => ListService.AisleOrder(g.Key)).Select(g => new ItemGroup(FamilyText.AisleName((Aisle)g.Key), [.. g]))]
            : open.Any() ? [new ItemGroup(null, [.. open])] : [];
        return Page();
    }

    public async Task<IActionResult> OnPostAddAsync(long id, string? text)
        => After((await lists.AddAsync(Family, id, text, HttpContext.RequestAborted)).Problem, RedirectToPage("/Family/Lists/View", new { id }));

    /// <summary>A click on a check, from here or from the start page: the id of the entry, with a minus it opens again.</summary>
    public async Task<IActionResult> OnPostCheckAsync(string? item, string? returnUrl)
    {
        if (!long.TryParse(item, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var id) || id == 0)
        {
            return NotFound();
        }

        var checkedOff = await lists.CheckAsync(Family, Math.Abs(id), id > 0, Today, HttpContext.RequestAborted);
        return After(checkedOff.Problem, Back(returnUrl, Url.Page("/Family/Lists/Index")!));
    }

    public async Task<IActionResult> OnPostClearAsync(long id)
        => After((await lists.ClearDoneAsync(Family, id, HttpContext.RequestAborted)).Problem, RedirectToPage("/Family/Lists/View", new { id }));
}
