using MatFamily.Data;
using MatFamily.Services;

namespace MatFamily.Pages.Recipes;

public sealed class IndexModel(KitchenService kitchen) : FamilyPageModel
{
    public string? Search { get; private set; }

    public List<Recipe> Recipes { get; private set; } = [];

    public async Task OnGetAsync(string? q)
    {
        Search = string.IsNullOrWhiteSpace(q) ? null : q.Trim();
        Recipes = await kitchen.RecipesAsync(Family, Search, HttpContext.RequestAborted);
    }
}
