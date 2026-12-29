using MatFamily.Data;
using MatFamily.Domain.Calendar;

namespace MatFamily.Services;

/// <summary>What the start page (and the start of an app) shows: today first, then what comes.</summary>
public sealed record HomeModel(
    DateOnly Today,
    IReadOnlyList<Occurrence> Now,
    IReadOnlyList<Occurrence> Soon,
    IReadOnlyList<ListItem> Tasks,
    IReadOnlyList<ListInfo> Lists,
    IReadOnlyList<Meal> Meals,
    IReadOnlyList<Post> Posts);

/// <summary>The day of a family in one look: events, tasks, food, lists and the last posts.</summary>
public sealed class HomeService(CalendarService calendar, ListService lists, KitchenService kitchen, BoardService board)
{
    public const int DaysAhead = 7;

    public async Task<HomeModel> GetAsync(FamilyContext family, DateOnly today, CancellationToken ct = default)
    {
        var events = await calendar.BetweenAsync(family, today, today.AddDays(DaysAhead), ct: ct);
        return new HomeModel(
            today,
            [.. events.Where(e => e.On(today))],
            [.. events.Where(e => e.Start > today).Take(6)],
            await lists.DueAsync(family, today, ct: ct),
            await lists.ListsAsync(family, ct),
            await kitchen.MealsAsync(family, today, today, ct),
            (await board.PageAsync(family, count: 2, ct: ct)).Posts);
    }
}
