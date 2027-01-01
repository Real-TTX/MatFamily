using System.Globalization;
using MatFamily.Data;
using MatFamily.Domain.Shopping;
using Microsoft.EntityFrameworkCore;

namespace MatFamily.Services;

public sealed record RecipeInput(string? Name, string? Ingredients, string? Steps, int Servings, int? Minutes, string? SourceUrl, bool IsFavorite);

public sealed record MealInput(DateOnly Date, MealKind Kind, string? Text, long? RecipeId);

/// <summary>The recipes, the meal plan, and the way from both onto the shopping list.</summary>
public sealed class KitchenService(MatFamilyDb db, PhotoService photos)
{
    public const int MaxServings = 50;

    public async Task<List<Recipe>> RecipesAsync(FamilyContext family, string? search = null, CancellationToken ct = default)
    {
        var query = db.Recipes.AsNoTracking().Where(r => r.CircleId == family.CircleId);
        foreach (var word in (Fields.Clean(search) ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(5))
        {
            var like = "%" + word.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            query = query.Where(r => EF.Functions.ILike(r.Name, like) || EF.Functions.ILike(r.Ingredients, like));
        }

        var list = await query.ToListAsync(ct);
        return [.. list.OrderByDescending(r => r.IsFavorite).ThenBy(r => r.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    public Task<Recipe?> FindAsync(FamilyContext family, long id, CancellationToken ct = default)
        => db.Recipes.FirstOrDefaultAsync(r => r.Id == id && r.CircleId == family.CircleId, ct);

    /// <summary>The ingredients, one per line, for other servings.</summary>
    public static IReadOnlyList<Amount> Ingredients(Recipe recipe, int? servings = null)
        => [.. recipe.Ingredients.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(l => Amounts.Scale(Amounts.Read(l), recipe.Servings, servings ?? recipe.Servings))];

    public async Task<Outcome<Recipe>> SaveAsync(FamilyContext family, long? id, RecipeInput input, byte[]? photo = null, bool removePhoto = false, CancellationToken ct = default)
    {
        if (!family.CanEdit)
        {
            return Problems.Denied;
        }

        if (Check(input) is { } problem)
        {
            return problem;
        }

        Recipe? recipe;
        if (id is { } known)
        {
            recipe = await FindAsync(family, known, ct);
            if (recipe is null)
            {
                return Problems.Missing;
            }
        }
        else
        {
            recipe = new Recipe { CircleId = family.CircleId };
            db.Recipes.Add(recipe);
        }

        Photo? added = null;
        if (photo is not null)
        {
            var made = await photos.MakeAsync(family, photo, ct: ct);
            if (!made.Ok)
            {
                return made.Problem!;
            }

            added = made.Value!;
        }

        recipe.Name = input.Name!.Trim();
        recipe.Ingredients = (input.Ingredients ?? string.Empty).ReplaceLineEndings("\n").Trim();
        recipe.Steps = (input.Steps ?? string.Empty).ReplaceLineEndings("\n").Trim();
        recipe.Servings = input.Servings;
        recipe.Minutes = input.Minutes;
        recipe.SourceUrl = CalendarService.Blank(input.SourceUrl);
        recipe.IsFavorite = input.IsFavorite;

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var old = recipe.PhotoId;
        if (added is not null)
        {
            db.Photos.Add(added);
            await db.SaveChangesAsync(ct);
            recipe.PhotoId = added.Id;
        }
        else if (removePhoto)
        {
            recipe.PhotoId = null;
        }

        await db.SaveChangesAsync(ct);
        if (old is not null && old != recipe.PhotoId)
        {
            await db.Photos.IgnoreQueryFilters().Where(p => p.Id == old).ExecuteDeleteAsync(ct);
        }

        await transaction.CommitAsync(ct);
        return recipe;
    }

    public async Task<Outcome<Recipe>> FavoriteAsync(FamilyContext family, long id, bool on, CancellationToken ct = default)
    {
        if (await FindAsync(family, id, ct) is not { } recipe)
        {
            return Problems.Missing;
        }

        if (!family.CanEdit)
        {
            return Problems.Denied;
        }

        recipe.IsFavorite = on;
        await db.SaveChangesAsync(ct);
        return recipe;
    }

    /// <summary>Its photo goes for good at once, with its bytes: nothing brings it back, and whoever makes room in their storage has it now and not in 30 days.</summary>
    public async Task<Problem?> DeleteAsync(FamilyContext family, long id, CancellationToken ct = default)
    {
        if (await FindAsync(family, id, ct) is not { } recipe)
        {
            return Problems.Missing;
        }

        if (!family.CanDelete(recipe))
        {
            return Problems.Denied;
        }

        await using var transaction = await db.Database.BeginTransactionAsync(ct);

        // the plan keeps the name of what was eaten
        await db.Meals.Where(m => m.RecipeId == id).ExecuteUpdateAsync(s => s.SetProperty(m => m.RecipeId, (long?)null).SetProperty(m => m.Text, recipe.Name), ct);
        var photo = recipe.PhotoId;
        recipe.PhotoId = null;
        db.Recipes.Remove(recipe);
        await db.SaveChangesAsync(ct);
        await db.Photos.IgnoreQueryFilters().Where(p => p.Id == photo).ExecuteDeleteAsync(ct);
        await transaction.CommitAsync(ct);
        return null;
    }

    // ---- the plan --------------------------------------------------------------------------------------------------------------------------------

    public Task<List<Meal>> MealsAsync(FamilyContext family, DateOnly from, DateOnly to, CancellationToken ct = default)
        => db.Meals.AsNoTracking().Include(m => m.Recipe).Where(m => m.CircleId == family.CircleId && m.Date >= from && m.Date <= to)
            .OrderBy(m => m.Date).ThenBy(m => m.Kind == MealKind.Snack ? 25 : (int)m.Kind * 10).ThenBy(m => m.Id).ToListAsync(ct);

    public Task<Meal?> FindMealAsync(FamilyContext family, long id, CancellationToken ct = default)
        => db.Meals.Include(m => m.Recipe).FirstOrDefaultAsync(m => m.Id == id && m.CircleId == family.CircleId, ct);

    public async Task<Outcome<Meal>> SaveMealAsync(FamilyContext family, long? id, MealInput input, CancellationToken ct = default)
    {
        if (!family.CanEdit)
        {
            return Problems.Denied;
        }

        var text = (input.Text ?? string.Empty).Trim();
        Recipe? recipe = null;
        if (input.RecipeId is { } recipeId)
        {
            recipe = await FindAsync(family, recipeId, ct);
            if (recipe is null)
            {
                return Problems.At("RecipeId", "Problem.Choice");
            }
        }
        else if (text.Length == 0)
        {
            return Problems.At("Text", "Meals.WhatToEat");
        }

        if (text.Length > 200)
        {
            return Problems.At("Text", "Problem.TooLong", 200);
        }

        if (!Enum.IsDefined(input.Kind))
        {
            return Problems.At("Kind", "Problem.Choice");
        }

        if (input.Date.Year is < 1900 or > 2200)
        {
            return Problems.At("Date", "Problem.Date");
        }

        Meal? meal;
        if (id is { } known)
        {
            meal = await FindMealAsync(family, known, ct);
            if (meal is null)
            {
                return Problems.Missing;
            }
        }
        else
        {
            meal = new Meal { CircleId = family.CircleId };
            db.Meals.Add(meal);
        }

        meal.Date = input.Date;
        meal.Kind = input.Kind;
        meal.RecipeId = recipe?.Id;
        meal.Recipe = recipe;
        meal.Text = text;
        await db.SaveChangesAsync(ct);
        return meal;
    }

    public async Task<Problem?> DeleteMealAsync(FamilyContext family, long id, CancellationToken ct = default)
    {
        if (await FindMealAsync(family, id, ct) is not { } meal)
        {
            return Problems.Missing;
        }

        if (!family.CanEdit)
        {
            return Problems.Denied; // the plan is everybody's: a child may also change what others planned
        }

        db.Meals.Remove(meal);
        await db.SaveChangesAsync(ct);
        return null;
    }

    // ---- onto the shopping list -------------------------------------------------------------------------------------------------------------------

    /// <summary>What the recipes of a period need, added up, in the servings of each recipe.</summary>
    public async Task<IReadOnlyList<Amount>> NeedsAsync(FamilyContext family, DateOnly from, DateOnly to, CancellationToken ct = default)
        => Amounts.Sum((await MealsAsync(family, from, to, ct)).Where(m => m.Recipe is not null).SelectMany(m => Ingredients(m.Recipe!)));

    /// <summary>Puts lines ("500 g Mehl") onto a shopping list; without a list the first shopping list, and one is made when there is none. Answers the list and how many.</summary>
    public async Task<Outcome<(FamilyList List, int Count)>> ShopAsync(FamilyContext family, long? listId, IReadOnlyList<string> lines, CancellationToken ct = default)
    {
        if (!family.CanEdit)
        {
            return Problems.Denied;
        }

        var amounts = lines.Where(l => !string.IsNullOrWhiteSpace(l) && l.Length <= 300).Take(300).Select(Amounts.Read).ToList();
        if (amounts.Count == 0)
        {
            return Problems.At("Lines", "Recipes.NothingChosen");
        }

        var list = await db.Lists.Where(l => l.CircleId == family.CircleId && l.Kind == ListKind.Shopping && (listId == null || l.Id == listId)).OrderBy(l => l.SortOrder).ThenBy(l => l.Id).FirstOrDefaultAsync(ct);
        if (list is null)
        {
            if (listId is not null)
            {
                return Problems.At("ListId", "Problem.Choice");
            }

            list = new FamilyList { CircleId = family.CircleId, Name = Localization.Text.T("Lists.Shopping"), Kind = ListKind.Shopping, SortOrder = 1 };
            db.Lists.Add(list);
            await db.SaveChangesAsync(ct);
        }

        var all = await db.Items.Where(i => i.ListId == list.Id).ToListAsync(ct);
        var touched = ListService.AddShopping(list, all, amounts, all.Select(i => i.SortOrder).DefaultIfEmpty().Max());
        db.Items.AddRange(touched.Where(i => i.Id == 0));
        await db.SaveChangesAsync(ct);
        return (list, touched.Count);
    }

    /// <summary>A line of a recipe as it goes onto the list.</summary>
    public static string Line(Amount amount) => (amount.Quantity(CultureInfo.CurrentUICulture) + " " + amount.Name).Trim();

    private static Problem? Check(RecipeInput input)
    {
        if (CircleService.Check("Name", (input.Name ?? string.Empty).Trim(), 200) is { } name)
        {
            return name;
        }

        if (input.Ingredients?.Length > 10000)
        {
            return Problems.At("Ingredients", "Problem.TooLong", 10000);
        }

        if (input.Steps?.Length > 20000)
        {
            return Problems.At("Steps", "Problem.TooLong", 20000);
        }

        if (input.Servings is < 1 or > MaxServings)
        {
            return Problems.At("Servings", "Problem.Range", 1, MaxServings);
        }

        if (input.Minutes is < 1 or > 2880)
        {
            return Problems.At("Minutes", "Problem.Range", 1, 2880);
        }

        return !string.IsNullOrWhiteSpace(input.SourceUrl) && !IsWebAddress(input.SourceUrl) ? Problems.At("SourceUrl", "Recipes.SourceInvalid") : null;
    }

    /// <summary>Only http and https: the address becomes a link on the page of the recipe.</summary>
    private static bool IsWebAddress(string text)
        => text.Trim().Length <= 1000 && Uri.TryCreate(text.Trim(), UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https";
}
