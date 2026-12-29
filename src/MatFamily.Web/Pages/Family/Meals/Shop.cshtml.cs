using System.Globalization;
using MatFamily.Controls;
using MatFamily.Data;
using MatFamily.Services;
using Microsoft.AspNetCore.Mvc;

namespace MatFamily.Pages.Meals;

/// <summary>What the recipes of a week need, summed up: untick what is at home, the rest goes onto a shopping list.</summary>
public sealed class ShopModel(KitchenService kitchen, ListService lists) : FamilyPageModel
{
    [BindProperty(SupportsGet = true)] public string? Date { get; set; }

    [BindProperty] public List<string> Lines { get; set; } = [];

    [BindProperty] public string? ListId { get; set; }

    public List<string> Needs { get; private set; } = [];

    public List<Choice> ShoppingLists { get; private set; } = [];

    public DateOnly From => Day(Date) ?? Today;

    public async Task<IActionResult> OnGetAsync()
    {
        if (!Family.CanEdit)
        {
            return RedirectToPage("/Family/Meals/Index");
        }

        await ShowAsync();
        Lines = Needs;
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var done = await kitchen.ShopAsync(Family, long.TryParse(ListId, CultureInfo.InvariantCulture, out var id) ? id : null, Lines, HttpContext.RequestAborted);
        if (done.Problem is { } problem)
        {
            return await RefusedAsync(problem);
        }

        Flash(Localization.Text.T("Recipes.OnList", done.Value.Count, done.Value.List.Name));
        return RedirectToPage("/Family/Lists/View", new { id = done.Value.List.Id });
    }

    protected override async Task ShowAsync()
    {
        // the days that are over need nothing any more
        var from = From < Today ? Today : From;
        var to = From.AddDays(6);
        Needs = to < from ? [] : [.. (await kitchen.NeedsAsync(Family, from, to, HttpContext.RequestAborted)).Select(KitchenService.Line)];
        ShoppingLists = [.. (await lists.ListsAsync(Family, HttpContext.RequestAborted)).Where(l => l.Kind == ListKind.Shopping).Select(l => new Choice(l.Id.ToString(CultureInfo.InvariantCulture), l.Name))];
        ListId ??= ShoppingLists.FirstOrDefault()?.Value;
    }
}
