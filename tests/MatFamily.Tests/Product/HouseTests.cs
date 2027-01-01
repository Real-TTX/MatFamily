using MatFamily.Data;
using MatFamily.Domain.Calendar;
using MatFamily.Domain.Shopping;
using MatFamily.Localization;
using MatFamily.Services;
using MatFamily.Tests.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MatFamily.Tests.Product;

/// <summary>Lists, recipes, meals and the board.</summary>
public sealed class HouseTests(FamilyDb db) : IClassFixture<FamilyDb>
{
    private static readonly DateOnly Today = new(2027, 3, 1);

    private static Task<long> ListAsync(Family f, ListKind kind) => f.DoAsync(f.Anna, async (s, c) => (await s.GetRequiredService<ListService>().ListsAsync(c)).First(l => l.Kind == kind).Id);

    private static Task<List<ListItem>> ItemsAsync(Family f, long list)
        => f.DoAsync(f.Anna, async (s, c) => { var lists = s.GetRequiredService<ListService>(); return await lists.ItemsAsync(c, (await lists.FindAsync(c, list))!); });

    [DbFact]
    public async Task The_shopping_list_reads_amounts_adds_them_up_and_sorts_by_the_shop()
    {
        var f = await db.NewAsync();
        var list = await ListAsync(f, ListKind.Shopping);
        await f.DoAsync<ListService, Outcome<List<ListItem>>>(f.Anna, (s, c) => s.AddAsync(c, list, "Spülmittel\n1 l Milch\nÄpfel"));
        await f.DoAsync<ListService, Outcome<List<ListItem>>>(f.Anna, (s, c) => s.AddAsync(c, list, "2 l Milch"));
        var items = await ItemsAsync(f, list);
        Assert.Equal(["Äpfel", "Milch", "Spülmittel"], items.Select(i => i.Text));
        Assert.Equal("3 l", items[1].Quantity);
        Assert.Equal((int)Aisle.Produce, items[0].Aisle);
    }

    [DbFact]
    public async Task A_group_somebody_chose_is_kept_for_the_next_time()
    {
        var f = await db.NewAsync();
        var list = await ListAsync(f, ListKind.Shopping);
        var item = (await f.DoAsync<ListService, Outcome<List<ListItem>>>(f.Anna, (s, c) => s.AddAsync(c, list, "Zwetschgenknödel"))).Value![0];
        await f.DoAsync<ListService, Outcome<ListItem>>(f.Anna, (s, c) => s.UpdateItemAsync(c, item.Id, new ItemInput("Zwetschgenknödel", null, Aisle.Frozen, null, null, null, null, null)));
        await f.DoAsync<ListService, Outcome<ListItem>>(f.Anna, (s, c) => s.CheckAsync(c, item.Id, true, Today));
        var again = (await f.DoAsync<ListService, Outcome<List<ListItem>>>(f.Anna, (s, c) => s.AddAsync(c, list, "Zwetschgenknödel"))).Value![0];
        Assert.NotEqual(item.Id, again.Id);
        Assert.Equal((int)Aisle.Frozen, again.Aisle);
        Assert.Equal(1, (await f.DoAsync<ListService, Outcome<int>>(f.Anna, (s, c) => s.ClearDoneAsync(c, list))).Value);
        Assert.Single(await ItemsAsync(f, list));
    }

    [DbFact]
    public async Task A_repeating_task_moves_on_when_it_is_checked_off()
    {
        var f = await db.NewAsync();
        var list = await ListAsync(f, ListKind.Tasks);
        var item = (await f.DoAsync<ListService, Outcome<List<ListItem>>>(f.Anna, (s, c) => s.AddAsync(c, list, "Bins out"))).Value![0];
        var weekly = new Repeat(RepeatUnit.Week, 1, Until: Today.AddDays(7));
        Assert.Null((await f.DoAsync<ListService, Outcome<ListItem>>(f.Anna, (s, c) => s.UpdateItemAsync(c, item.Id, new ItemInput("Bins out", null, null, null, c.Me.Id, Today, new(8, 0), weekly)))).Problem);

        var first = (await f.DoAsync<ListService, Outcome<ListItem>>(f.Anna, (s, c) => s.CheckAsync(c, item.Id, true, Today))).Value!;
        Assert.Equal((false, Today.AddDays(7)), (first.IsDone, first.DueDate!.Value));
        var last = (await f.DoAsync<ListService, Outcome<ListItem>>(f.Anna, (s, c) => s.CheckAsync(c, item.Id, true, Today.AddDays(7)))).Value!;
        Assert.True(last.IsDone);

        // a time without a date says so
        Assert.Equal("DueDate", (await f.DoAsync<ListService, Outcome<ListItem>>(f.Anna, (s, c) => s.UpdateItemAsync(c, item.Id, new ItemInput("Bins out", null, null, null, null, null, new(8, 0), null)))).Problem?.Field);
    }

    [DbFact]
    public async Task A_guest_does_not_check_off_and_an_assignee_is_of_the_circle()
    {
        var f = await db.NewAsync();
        var other = await db.NewAsync();
        var guest = await f.JoinedAsync("Oma", MemberRole.Guest);
        var list = await ListAsync(f, ListKind.Tasks);
        var item = (await f.DoAsync<ListService, Outcome<List<ListItem>>>(f.Anna, (s, c) => s.AddAsync(c, list, "Bins out"))).Value![0];
        Assert.True((await f.DoAsync<ListService, Outcome<ListItem>>(guest, (s, c) => s.CheckAsync(c, item.Id, true, Today))).Problem?.Forbidden);
        var stranger = await other.DoAsync(other.Anna, (_, c) => Task.FromResult(c.Me.Id));
        Assert.Equal("AssigneeId", (await f.DoAsync<ListService, Outcome<ListItem>>(f.Anna, (s, c) => s.UpdateItemAsync(c, item.Id, new ItemInput("Bins out", null, null, null, stranger, null, null, null)))).Problem?.Field);
    }

    [DbFact]
    public async Task The_ingredients_of_the_week_go_onto_the_list()
    {
        var f = await db.NewAsync();
        var recipe = (await f.DoAsync<KitchenService, Outcome<Recipe>>(f.Anna, (s, c) => s.SaveAsync(c, null, new RecipeInput("Pancakes", "250 g Mehl\n3 Eier\nSalz", "Mix.\nBake.", 4, 20, null, false)))).Value!;
        Assert.Equal(["500 g Mehl", "6 Eier", "Salz"], Languages.In("de", () => KitchenService.Ingredients(recipe, 8).Select(KitchenService.Line).ToList()));

        foreach (var day in new[] { Today, Today.AddDays(2) })
        {
            Assert.Null((await f.DoAsync<KitchenService, Outcome<Meal>>(f.Anna, (s, c) => s.SaveMealAsync(c, null, new MealInput(day, MealKind.Dinner, null, recipe.Id)))).Problem);
        }

        var needs = await f.DoAsync(f.Anna, async (s, c) => (await s.GetRequiredService<KitchenService>().NeedsAsync(c, Today, Today.AddDays(6))).Select(KitchenService.Line).ToList());
        Assert.Contains("500 g Mehl", needs);
        Assert.Contains("6 Eier", needs);
        var shopped = await f.DoAsync<KitchenService, Outcome<(FamilyList List, int Count)>>(f.Anna, (s, c) => s.ShopAsync(c, null, needs));
        Assert.Equal(3, shopped.Value.Count);
        Assert.Equal(3, (await ItemsAsync(f, shopped.Value.List.Id)).Count);

        // a meal needs a recipe or a word; the recipe of a deleted one leaves the meal with its name
        Assert.NotNull((await f.DoAsync<KitchenService, Outcome<Meal>>(f.Anna, (s, c) => s.SaveMealAsync(c, null, new MealInput(Today, MealKind.Lunch, " ", null)))).Problem);
    }

    [DbFact]
    public async Task A_post_has_photos_likes_and_comments_and_only_its_circle_sees_the_photo()
    {
        var f = await db.NewAsync();
        var other = await db.NewAsync();
        var ben = await f.JoinedAsync("Ben", MemberRole.Guest);
        Assert.Equal("Photos", (await f.DoAsync<BoardService, Outcome<Post>>(f.Anna, (s, c) => s.AddAsync(c, "x", [[1, 2, 3]]))).Problem?.Field);
        Assert.NotNull((await f.DoAsync<BoardService, Outcome<Post>>(f.Anna, (s, c) => s.AddAsync(c, "  ", []))).Problem);
        var post = (await f.DoAsync<BoardService, Outcome<Post>>(f.Anna, (s, c) => s.AddAsync(c, "Holiday", [Png]))).Value!;
        var photo = post.Photos[0].Id;
        Assert.NotNull(await f.AsAsync(ben, s => s.GetRequiredService<PhotoService>().ReadAsync(ben, photo)));
        Assert.Null(await f.AsAsync(other.Anna, s => s.GetRequiredService<PhotoService>().ReadAsync(other.Anna, photo)));

        // a guest likes and comments, once each
        await f.DoAsync<BoardService, Outcome<int>>(ben, (s, c) => s.LikeAsync(c, post.Id, true));
        Assert.Equal(1, (await f.DoAsync<BoardService, Outcome<int>>(ben, (s, c) => s.LikeAsync(c, post.Id, true))).Value);
        var comment = (await f.DoAsync<BoardService, Outcome<PostComment>>(ben, (s, c) => s.CommentAsync(c, post.Id, "Nice"))).Value!;

        Assert.True((await f.DoAsync<BoardService, Problem?>(ben, (s, c) => s.DeleteAsync(c, post.Id)))?.Forbidden);
        Assert.Null(await f.DoAsync<BoardService, Problem?>(f.Anna, (s, c) => s.DeleteCommentAsync(c, comment.Id)));
        Assert.Null(await f.DoAsync<BoardService, Problem?>(f.Anna, (s, c) => s.DeleteAsync(c, post.Id)));
        Assert.Null(await f.AsAsync(f.Anna, s => s.GetRequiredService<PhotoService>().ReadAsync(f.Anna, photo)));
        Assert.False(await f.AsAsync(f.Anna, s => s.GetRequiredService<MatFamilyDb>().Set<PhotoContent>().AnyAsync(p => p.Id == photo)));
    }

    /// <summary>The photo of a deleted recipe is gone with its bytes, and the one of a deleted circle counts for nobody: who makes room in their storage has it now and not in 30 days.</summary>
    [DbFact]
    public async Task A_deleted_photo_counts_no_longer()
    {
        var f = await db.NewAsync();
        var input = new RecipeInput("Waffles", "250 g Mehl", "Bake.", 4, 20, null, false);
        Task<long> BytesAsync() => f.AsAsync(f.Anna, async s => (await s.GetRequiredService<PersonDataService>().UsageAsync(f.Anna)).Bytes);
        Task<Recipe> AddAsync() => f.DoAsync<KitchenService, Recipe>(f.Anna, async (s, c) => (await s.SaveAsync(c, null, input, Png)).Value!);
        var recipe = await AddAsync();
        var kept = await AddAsync();
        var both = await BytesAsync();
        Assert.Null((await f.DoAsync<KitchenService, Outcome<Meal>>(f.Anna, (s, c) => s.SaveMealAsync(c, null, new MealInput(Today, MealKind.Dinner, null, recipe.Id)))).Problem);
        Assert.Null(await f.DoAsync<KitchenService, Problem?>(f.Anna, (s, c) => s.DeleteAsync(c, recipe.Id)));
        Assert.Equal(both - Png.Length, await BytesAsync());
        await f.AsAsync(f.Anna, async s =>
        {
            var data = s.GetRequiredService<MatFamilyDb>();
            Assert.Equal([kept.PhotoId!.Value], await data.Photos.IgnoreQueryFilters().Where(p => p.CircleId == f.CircleId).Select(p => p.Id).ToListAsync());
            Assert.False(await data.PhotoContents.AnyAsync(p => p.Id == recipe.PhotoId));
            Assert.True(await data.Recipes.IgnoreQueryFilters().AnyAsync(r => r.Id == recipe.Id)); // the recipe itself rests for 30 days
            Assert.Equal("Waffles", (await data.Meals.SingleAsync(m => m.CircleId == f.CircleId)).Text);
            return 0;
        });

        Assert.Null(await f.DoAsync<CircleService, Problem?>(f.Anna, (s, c) => s.DeleteAsync(c)));
        Assert.Equal(both - (2 * Png.Length), await BytesAsync());
    }

    /// <summary>A recipe that was deleted before its photo went with it: the next housekeeping takes the photo.</summary>
    [DbFact]
    public async Task The_housekeeping_takes_the_photos_of_deleted_recipes()
    {
        var f = await db.NewAsync();
        async Task<Recipe> AddAsync(string name)
            => (await f.DoAsync<KitchenService, Outcome<Recipe>>(f.Anna, (s, c) => s.SaveAsync(c, null, new RecipeInput(name, "250 g Mehl", null, 4, null, null, false), Png))).Value!;
        var (old, kept) = (await AddAsync("Old"), await AddAsync("Kept"));
        await f.AsAsync(f.Anna, async s =>
        {
            var data = s.GetRequiredService<MatFamilyDb>();
            await data.Recipes.Where(r => r.Id == old.Id).ExecuteUpdateAsync(x => x.SetProperty(r => r.UpdateState, SoftEntity.Deleted));
            await s.GetRequiredService<FamilyHousekeeping>().CleanUpAsync(DateTime.UtcNow);
            Assert.Equal([kept.PhotoId!.Value], await data.Photos.IgnoreQueryFilters().Where(p => p.CircleId == f.CircleId).Select(p => p.Id).ToListAsync());
            return 0;
        });
    }

    /// <summary>One pixel.</summary>
    private static byte[] Png => Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");
}
