using MatFamily.Data;
using MatFamily.Domain.Calendar;
using MatFamily.Services;
using MatFamily.Tests.Platform;
using Microsoft.Extensions.DependencyInjection;

namespace MatFamily.Tests.Product;

/// <summary>Events and series: the days they take place, a change of one, of the following ones and of all, private ones, birthdays, the subscription.</summary>
public sealed class CalendarTests(FamilyDb db) : IClassFixture<FamilyDb>
{
    private static readonly DateOnly Monday = new(2027, 3, 1);

    private static EventInput Input(string title, DateOnly day, Repeat? repeat = null, TimeOnly? start = null, TimeOnly? end = null, bool isPrivate = false, params long[] members)
        => new(title, day, start, null, end, null, null, repeat, isPrivate, null, members);

    private static Task<List<string>> DaysAsync(Family f, long person, DateOnly? from = null, DateOnly? to = null)
        => f.DoAsync(person, async (s, c) => (await s.GetRequiredService<CalendarService>().BetweenAsync(c, from ?? Monday, to ?? Monday.AddDays(34))).Select(o => $"{o.Start:MM-dd} {o.Title}").ToList());

    private static async Task<long> WeeklyAsync(Family f)
        => (await f.DoAsync<CalendarService, Outcome<CalendarEvent>>(f.Anna, (s, c) => s.CreateAsync(c, Input("Sport", Monday, new Repeat(RepeatUnit.Week, 1), new(17, 0), new(18, 0))))).Value!.Id;

    [DbFact]
    public async Task A_series_shows_every_time_and_one_of_them_can_move()
    {
        var f = await db.NewAsync();
        var id = await WeeklyAsync(f);
        Assert.Equal(["03-01 Sport", "03-08 Sport", "03-15 Sport", "03-22 Sport", "03-29 Sport"], await DaysAsync(f, f.Anna));

        var moved = await f.DoAsync<CalendarService, Outcome<CalendarEvent>>(f.Anna, (s, c) => s.UpdateAsync(c, id, Monday.AddDays(7), SeriesScope.One, Input("Match", Monday.AddDays(8))));
        Assert.Null(moved.Problem);
        Assert.Equal(["03-01 Sport", "03-09 Match", "03-15 Sport", "03-22 Sport", "03-29 Sport"], await DaysAsync(f, f.Anna));

        Assert.Null(await f.DoAsync<CalendarService, Problem?>(f.Anna, (s, c) => s.DeleteAsync(c, id, Monday.AddDays(14), SeriesScope.One)));
        Assert.Equal(["03-01 Sport", "03-09 Match", "03-22 Sport", "03-29 Sport"], await DaysAsync(f, f.Anna));
    }

    [DbFact]
    public async Task This_and_the_following_leave_what_was_before()
    {
        var f = await db.NewAsync();
        var id = await WeeklyAsync(f);
        var changed = await f.DoAsync<CalendarService, Outcome<CalendarEvent>>(f.Anna,
            (s, c) => s.UpdateAsync(c, id, Monday.AddDays(14), SeriesScope.Following, Input("Yoga", Monday.AddDays(16), new Repeat(RepeatUnit.Week, 1))));
        Assert.Null(changed.Problem);
        Assert.Equal(["03-01 Sport", "03-08 Sport", "03-17 Yoga", "03-24 Yoga", "03-31 Yoga"], await DaysAsync(f, f.Anna));

        Assert.Null(await f.DoAsync<CalendarService, Problem?>(f.Anna, (s, c) => s.DeleteAsync(c, changed.Value!.Id, Monday.AddDays(23), SeriesScope.Following)));
        Assert.Equal(["03-01 Sport", "03-08 Sport", "03-17 Yoga"], await DaysAsync(f, f.Anna));
    }

    [DbFact]
    public async Task All_of_a_series_changes_and_goes_together()
    {
        var f = await db.NewAsync();
        var id = await WeeklyAsync(f);
        var saved = await f.DoAsync<CalendarService, Outcome<CalendarEvent>>(f.Anna, (s, c) => s.UpdateAsync(c, id, Monday, SeriesScope.All, Input("Swimming", Monday, new Repeat(RepeatUnit.Week, 2))));
        Assert.Null(saved.Problem);
        Assert.Equal(["03-01 Swimming", "03-15 Swimming", "03-29 Swimming"], await DaysAsync(f, f.Anna));
        Assert.Null(await f.DoAsync<CalendarService, Problem?>(f.Anna, (s, c) => s.DeleteAsync(c, id, null, SeriesScope.All)));
        Assert.Empty(await DaysAsync(f, f.Anna));
    }

    [DbFact]
    public async Task A_day_that_was_moved_goes_with_its_series()
    {
        var f = await db.NewAsync();
        var id = await WeeklyAsync(f);
        foreach (var week in (int[])[1, 3])
        {
            var moved = await f.DoAsync<CalendarService, Outcome<CalendarEvent>>(f.Anna, (s, c) => s.UpdateAsync(c, id, Monday.AddDays(7 * week), SeriesScope.One, Input("Match", Monday.AddDays((7 * week) + 1))));
            Assert.Null(moved.Problem);
        }

        Assert.Null(await f.DoAsync<CalendarService, Problem?>(f.Anna, (s, c) => s.DeleteAsync(c, id, Monday.AddDays(14), SeriesScope.Following)));
        Assert.Equal(["03-01 Sport", "03-09 Match"], await DaysAsync(f, f.Anna));
        Assert.Null(await f.DoAsync<CalendarService, Problem?>(f.Anna, (s, c) => s.DeleteAsync(c, id, null, SeriesScope.All)));
        Assert.Empty(await DaysAsync(f, f.Anna));
    }

    [DbFact]
    public async Task A_private_event_is_seen_by_its_people_only()
    {
        var f = await db.NewAsync();
        var ben = await f.JoinedAsync("Ben", MemberRole.Adult);
        var eve = await f.JoinedAsync("Eve", MemberRole.Adult);
        var evesMember = await f.DoAsync(eve, (_, c) => Task.FromResult(c.Me.Id));
        var made = await f.DoAsync<CalendarService, Outcome<CalendarEvent>>(f.Anna, (s, c) => s.CreateAsync(c, Input("Surprise", Monday, isPrivate: true, members: evesMember)));
        Assert.Null(made.Problem);

        Assert.Equal(["03-01 Surprise"], await DaysAsync(f, f.Anna));
        Assert.Equal(["03-01 Surprise"], await DaysAsync(f, eve));
        Assert.Empty(await DaysAsync(f, ben));
        Assert.Null(await f.DoAsync<CalendarService, CalendarEvent?>(ben, (s, c) => s.FindAsync(c, made.Value!.Id)));
        Assert.True((await f.DoAsync<CalendarService, Problem?>(ben, (s, c) => s.DeleteAsync(c, made.Value!.Id, null, SeriesScope.All)))?.NotFound);

        // nor in the subscription of Ben
        var token = await f.DoAsync<CircleService, Guid>(ben, (s, c) => s.FeedTokenAsync(c));
        var feed = await f.AsAsync(ben, s => s.GetRequiredService<FeedService>().WriteAsync(token, Monday));
        Assert.DoesNotContain("Surprise", feed);
        var evesToken = await f.DoAsync<CircleService, Guid>(eve, (s, c) => s.FeedTokenAsync(c));
        Assert.Contains("Surprise", await f.AsAsync(eve, s => s.GetRequiredService<FeedService>().WriteAsync(evesToken, Monday)));
    }

    [DbFact]
    public async Task A_guest_reads_and_a_child_deletes_only_its_own()
    {
        var f = await db.NewAsync();
        var guest = await f.JoinedAsync("Oma", MemberRole.Guest);
        var child = await f.JoinedAsync("Leo", MemberRole.Child);
        var id = await WeeklyAsync(f);
        Assert.Equal(5, (await DaysAsync(f, guest)).Count);
        Assert.True((await f.DoAsync<CalendarService, Outcome<CalendarEvent>>(guest, (s, c) => s.CreateAsync(c, Input("Tea", Monday)))).Problem?.Forbidden);
        Assert.True((await f.DoAsync<CalendarService, Outcome<CalendarEvent>>(guest, (s, c) => s.UpdateAsync(c, id, null, SeriesScope.All, Input("Tea", Monday)))).Problem?.Forbidden);
        Assert.True((await f.DoAsync<CalendarService, Problem?>(child, (s, c) => s.DeleteAsync(c, id, null, SeriesScope.All)))?.Forbidden);
        var own = await f.DoAsync<CalendarService, Outcome<CalendarEvent>>(child, (s, c) => s.CreateAsync(c, Input("Party", Monday)));
        Assert.Null(await f.DoAsync<CalendarService, Problem?>(child, (s, c) => s.DeleteAsync(c, own.Value!.Id, null, SeriesScope.All)));
    }

    [DbFact]
    public async Task Birthdays_come_from_the_members()
    {
        var f = await db.NewAsync();
        await f.DoAsync<CircleService, Outcome<Member>>(f.Anna, (s, c) => s.AddMemberAsync(c, new MemberInput("Leo", null, MemberRole.Child, new DateOnly(2020, 2, 29))));
        var days = await f.DoAsync(f.Anna, async (s, c) => (await s.GetRequiredService<CalendarService>().BetweenAsync(c, new(2027, 2, 1), new(2028, 3, 1))).Where(o => o.IsBirthday).Select(o => o.Start).ToList());
        Assert.Equal([new(2027, 2, 28), new(2028, 2, 29)], days);
    }

    [DbFact]
    public async Task An_event_of_several_days_shows_from_its_middle_and_a_wrong_end_is_refused()
    {
        var f = await db.NewAsync();
        var trip = new EventInput("Trip", Monday, new(18, 0), Monday.AddDays(5), new(12, 0), null, null, null, false, null, []);
        Assert.Null((await f.DoAsync<CalendarService, Outcome<CalendarEvent>>(f.Anna, (s, c) => s.CreateAsync(c, trip))).Problem);
        Assert.Equal(["03-01 Trip"], await DaysAsync(f, f.Anna, Monday.AddDays(3), Monday.AddDays(3)));
        Assert.Equal("EndDate", (await f.DoAsync<CalendarService, Outcome<CalendarEvent>>(f.Anna, (s, c) => s.CreateAsync(c, trip with { EndDate = Monday.AddDays(-1) }))).Problem?.Field);
        Assert.Equal("EndTime", (await f.DoAsync<CalendarService, Outcome<CalendarEvent>>(f.Anna, (s, c) => s.CreateAsync(c, trip with { EndDate = Monday }))).Problem?.Field);
    }

    [DbFact]
    public async Task An_ended_subscription_answers_nothing()
    {
        var f = await db.NewAsync();
        await WeeklyAsync(f);
        var token = await f.DoAsync<CircleService, Guid>(f.Anna, (s, c) => s.FeedTokenAsync(c));
        Assert.Contains("SUMMARY:Sport", await f.AsAsync(f.Anna, s => s.GetRequiredService<FeedService>().WriteAsync(token, Monday)));
        var next = await f.DoAsync<CircleService, Guid>(f.Anna, (s, c) => s.FeedTokenAsync(c, renew: true));
        Assert.NotEqual(token, next);
        Assert.Null(await f.AsAsync(f.Anna, s => s.GetRequiredService<FeedService>().WriteAsync(token, Monday)));
        await f.DoAsync(f.Anna, async (s, c) => { await s.GetRequiredService<CircleService>().EndFeedAsync(c); return 0; });
        Assert.Null(await f.AsAsync(f.Anna, s => s.GetRequiredService<FeedService>().WriteAsync(next, Monday)));
    }
}
