using System.Globalization;
using MatFamily.Controls;
using MatFamily.Data;
using MatFamily.Localization;
using MatFamily.Services;
using Microsoft.AspNetCore.Mvc;

namespace MatFamily.Pages.Meals;

public sealed class EditModel(KitchenService kitchen) : FamilyPageModel
{
    [BindProperty(SupportsGet = true)] public long? Id { get; set; }

    [BindProperty(SupportsGet = true)] public string? Date { get; set; }

    [BindProperty] public string Kind { get; set; } = nameof(MealKind.Dinner);

    [BindProperty] public string? Text { get; set; }

    [BindProperty] public string? RecipeId { get; set; }

    public List<Choice> Kinds { get; } = [.. Enum.GetValues<MealKind>().Select(k => new Choice(k.ToString(), FamilyText.MealName(k)))];

    public List<Choice> Recipes { get; private set; } = [];

    public bool CanDelete { get; private set; }

    public string BackUrl => Url.Page("/Family/Meals/Index", new { date = Date })!;

    public async Task<IActionResult> OnGetAsync(long? recipe)
    {
        if (!Family.CanEdit)
        {
            return RedirectToPage("/Family/Meals/Index");
        }

        if (Id is { } id)
        {
            if (await kitchen.FindMealAsync(Family, id, HttpContext.RequestAborted) is not { } meal)
            {
                return NotFound();
            }

            (Date, Kind, Text, RecipeId) = (Dates.Iso(meal.Date), meal.Kind.ToString(), meal.Text, meal.RecipeId?.ToString(CultureInfo.InvariantCulture));
        }
        else
        {
            Date = Dates.Iso(Day(Date) ?? Today);
            RecipeId = recipe?.ToString(CultureInfo.InvariantCulture);
        }

        await ShowAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var day = Day(Date, nameof(Date));
        if (day is null && ModelState.IsValid)
        {
            ModelState.AddModelError(nameof(Date), Localization.Text.T("Problem.Required"));
        }

        if (!ModelState.IsValid)
        {
            await ShowAsync();
            return Page();
        }

        var saved = await kitchen.SaveMealAsync(Family, Id, new MealInput(day!.Value, Enum.TryParse<MealKind>(Kind, out var kind) ? kind : 0, Text,
            long.TryParse(RecipeId, CultureInfo.InvariantCulture, out var recipe) ? recipe : null), HttpContext.RequestAborted);
        return saved.Problem is { } problem ? await RefusedAsync(problem) : RedirectToPage("/Family/Meals/Index", new { date = Dates.Iso(day.Value) });
    }

    public async Task<IActionResult> OnPostDeleteAsync()
        => After(Id is { } id ? await kitchen.DeleteMealAsync(Family, id, HttpContext.RequestAborted) : Problems.Missing, RedirectToPage("/Family/Meals/Index", new { date = Date }));

    protected override async Task ShowAsync()
    {
        Recipes = [new(string.Empty, Localization.Text.T("Meals.NoRecipe")), .. (await kitchen.RecipesAsync(Family, null, HttpContext.RequestAborted)).Select(r => new Choice(r.Id.ToString(CultureInfo.InvariantCulture), r.Name))];
        CanDelete = Id is { } id && await kitchen.FindMealAsync(Family, id, HttpContext.RequestAborted) is { } meal && Family.CanEdit && meal is not null;
    }
}
