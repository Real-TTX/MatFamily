using System.Globalization;
using MatFamily.Controls;
using MatFamily.Data;
using MatFamily.Services;
using Microsoft.AspNetCore.Mvc;

namespace MatFamily.Pages.Recipes;

/// <summary>A recipe to cook by: the ingredients for as many as eat, onto the shopping list or into the plan.</summary>
public sealed class ViewModel(KitchenService kitchen, ListService lists) : FamilyPageModel
{
    [BindProperty(SupportsGet = true)] public long Id { get; set; }

    [BindProperty(SupportsGet = true)] public int? Servings { get; set; }

    [BindProperty] public List<string> Lines { get; set; } = [];

    [BindProperty] public string? ListId { get; set; }

    public Recipe Recipe { get; private set; } = null!;

    public int For { get; private set; }

    public List<string> Ingredients { get; private set; } = [];

    public List<string> Steps { get; private set; } = [];

    public List<Choice> ShoppingLists { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync()
    {
        if (await kitchen.FindAsync(Family, Id, HttpContext.RequestAborted) is null)
        {
            return NotFound();
        }

        await ShowAsync();
        Lines = Ingredients;
        return Page();
    }

    public async Task<IActionResult> OnPostShopAsync()
    {
        if (await kitchen.FindAsync(Family, Id, HttpContext.RequestAborted) is null)
        {
            return NotFound();
        }

        var done = await kitchen.ShopAsync(Family, long.TryParse(ListId, CultureInfo.InvariantCulture, out var id) ? id : null, Lines, HttpContext.RequestAborted);
        if (done.Problem is { } problem)
        {
            return await RefusedAsync(problem);
        }

        Flash(Localization.Text.T("Recipes.OnList", done.Value.Count, done.Value.List.Name));
        return RedirectToPage("/Family/Recipes/View", new { id = Id, servings = Servings });
    }

    public async Task<IActionResult> OnPostFavoriteAsync(bool on)
        => After((await kitchen.FavoriteAsync(Family, Id, on, HttpContext.RequestAborted)).Problem, RedirectToPage("/Family/Recipes/View", new { id = Id, servings = Servings }));

    protected override async Task ShowAsync()
    {
        Recipe = (await kitchen.FindAsync(Family, Id, HttpContext.RequestAborted))!;
        For = Math.Clamp(Servings ?? Recipe.Servings, 1, KitchenService.MaxServings);
        Ingredients = [.. KitchenService.Ingredients(Recipe, For).Select(KitchenService.Line).Distinct()];
        Steps = [.. Recipe.Steps.Split('\n', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)];
        ShoppingLists = [.. (await lists.ListsAsync(Family, HttpContext.RequestAborted)).Where(l => l.Kind == ListKind.Shopping).Select(l => new Choice(l.Id.ToString(CultureInfo.InvariantCulture), l.Name))];
        ListId ??= ShoppingLists.FirstOrDefault()?.Value;
    }
}
