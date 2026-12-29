using MatFamily.Data;
using MatFamily.Services;

namespace MatFamily.Pages.Meals;

/// <summary>The meals of a week, day by day.</summary>
public sealed class IndexModel(KitchenService kitchen) : FamilyPageModel
{
    public DateOnly From { get; private set; }

    public ILookup<DateOnly, Meal> Meals { get; private set; } = null!;

    public bool HasRecipes { get; private set; }

    public async Task OnGetAsync(string? date)
    {
        var day = Day(date) is { Year: > 1900 and < 9000 } d ? d : Today;
        From = day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
        var meals = await kitchen.MealsAsync(Family, From, From.AddDays(6), HttpContext.RequestAborted);
        Meals = meals.ToLookup(m => m.Date);
        HasRecipes = meals.Any(m => m.Recipe is not null);
    }
}
