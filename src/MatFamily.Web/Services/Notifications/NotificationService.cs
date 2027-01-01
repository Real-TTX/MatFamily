using MatFamily.Data;
using MatFamily.Localization;
using Microsoft.EntityFrameworkCore;

namespace MatFamily.Services.Notifications;

/// <summary>
/// Sends the notifications, once a minute:
/// - the reminder of an event, so long before it as it says, to the people who take part (nobody named: everybody of the circle but its guests), once per time;
/// - the reminder of a task at its time, to the person it is for (nobody: whoever made it);
/// - the overview of the day at <see cref="Person.DigestTime"/>, only when there is something.
/// And at once: a new post or comment (<see cref="PostedAsync"/>, <see cref="CommentedAsync"/>). A server that was down does not send old reminders.
/// Only people with a device (<see cref="PushDevice"/>) are looked at, and nobody while the host has switched MatFamily off.
/// </summary>
public sealed class NotificationService(IServiceScopeFactory scopes, ILogger<NotificationService> logger) : BackgroundService
{
    private static readonly TimeSpan Late = TimeSpan.FromMinutes(30);

    private static readonly TimeSpan DigestLate = TimeSpan.FromHours(2);

    /// <summary>When an all-day event "starts" for its reminder.</summary>
    private static readonly TimeOnly Morning = new(9, 0);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromSeconds(20), stoppingToken);
            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await RunOnceAsync(DateTime.UtcNow, stoppingToken);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    logger.LogWarning(ex, "The notifications failed; they are tried again in a minute.");
                }

                // at the start of the next minute: a reminder for 09:00 goes at 09:00, not at 09:00:59
                var now = DateTime.UtcNow;
                await Task.Delay(TimeSpan.FromSeconds(61 - now.Second) - TimeSpan.FromMilliseconds(now.Millisecond), stoppingToken);
            }
        }
        catch (OperationCanceledException)
        {
            // the app stops
        }
    }

    private sealed record Work(MatFamilyDb Db, PushService Push, LinkGenerator Links, Dictionary<long, Person> People, List<Member> Members);

    /// <summary>The people who can get something: with a device, an account that still signs in, and their circles (all, or only <paramref name="circleId"/>).</summary>
    private static async Task<Work?> PrepareAsync(IServiceProvider services, long? circleId, CancellationToken ct)
    {
        var host = services.GetRequiredService<Hosting.IFamilyHost>();
        if (!await host.IsOpenAsync(ct))
        {
            return null; // a click would lead to a page that is not there
        }

        var db = services.GetRequiredService<MatFamilyDb>();
        var people = await db.People.Where(u => db.PushDevices.Any(d => d.UserId == u.Id)
                && (circleId == null || db.Members.Any(m => m.CircleId == circleId && m.PersonId == u.Id))).ToDictionaryAsync(u => u.Id, ct);
        if (people.Count == 0)
        {
            return null;
        }

        var active = (await host.PeopleAsync(people.Keys, ct)).Where(p => p.IsActive).Select(p => p.Id).ToHashSet();
        people = people.Where(p => active.Contains(p.Key)).ToDictionary();
        if (people.Count == 0)
        {
            return null;
        }

        // every member of the circles these people are in (an event may be for somebody without an account too)
        var circles = await db.Members.Where(m => m.PersonId != null && people.Keys.Contains(m.PersonId.Value) && m.Circle!.UpdateState != SoftEntity.Deleted && (circleId == null || m.CircleId == circleId))
            .Select(m => m.CircleId).Distinct().ToListAsync(ct);
        var members = await db.Members.AsNoTracking().Where(m => circles.Contains(m.CircleId)).ToListAsync(ct);
        return new Work(db, services.GetRequiredService<PushService>(), services.GetRequiredService<LinkGenerator>(), people, members);
    }

    public async Task RunOnceAsync(DateTime now, CancellationToken ct)
    {
        using var scope = scopes.CreateScope();
        if (await PrepareAsync(scope.ServiceProvider, null, ct) is not { } work)
        {
            return;
        }

        await RemindOfEventsAsync(work, now, ct);
        await RemindOfTasksAsync(work, now, ct);
        await DigestAsync(work, now, ct);
    }

    private static async Task RemindOfEventsAsync(Work w, DateTime now, CancellationToken ct)
    {
        // the dates are floating (in the zone of each person): two days around today cover every zone, the longest reminder is a week
        var from = DateOnly.FromDateTime(now).AddDays(-2);
        var to = DateOnly.FromDateTime(now).AddDays(9);
        var circles = w.Members.Select(m => m.CircleId).Distinct().ToList();
        var events = await w.Db.Events.AsNoTracking().Include(e => e.Members).Include(e => e.Changes)
            .Where(e => circles.Contains(e.CircleId) && e.ReminderMinutes != null && e.StartDate <= to && (e.Rule != null || e.EndDate >= from))
            .AsSplitQuery().ToListAsync(ct);
        foreach (var e in events)
        {
            var members = w.Members.Where(m => m.CircleId == e.CircleId).ToList();
            foreach (var time in CalendarService.Occurrences(e, members, from, to))
            {
                var who = time.Members.Count > 0 ? time.Members : members.Where(m => m.Role != MemberRole.Guest && (!e.IsPrivate || m.PersonId == e.CreateUserId));
                foreach (var member in who)
                {
                    if (member.PersonId is not { } id || !w.People.TryGetValue(id, out var person) || !person.NotifyReminders)
                    {
                        continue;
                    }

                    var at = Moment(time.Start, time.StartTime ?? Morning, person.TimeZone).AddMinutes(-e.ReminderMinutes!.Value);
                    if (at > now || now - at > Late || await w.Db.SentReminders.AnyAsync(s => s.EventId == e.Id && s.PersonId == id && s.Date == time.Date, ct))
                    {
                        continue;
                    }

                    // first: a failing push service must not get the same reminder every minute
                    w.Db.SentReminders.Add(new SentReminder { EventId = e.Id, PersonId = id, Date = time.Date, SentDate = now });
                    await w.Db.SaveChangesAsync(ct);
                    var today = Dates.Today(person.TimeZone);
                    var url = w.Links.GetPathByPage("/Family/Calendar/Event", values: new { id = e.Id, date = Dates.Iso(time.Date) })!;
                    await w.Push.SendAsync(id, () => new PushPayload(
                        e.Title,
                        Dates.Relative(time.Start, time.StartTime, today) + (string.IsNullOrEmpty(e.Location) ? string.Empty : " · " + e.Location),
                        url,
                        $"event-{e.Id}"), ct);
                }
            }
        }

        await w.Db.SentReminders.Where(s => s.SentDate < now.AddDays(-30)).ExecuteDeleteAsync(ct);
    }

    private static async Task RemindOfTasksAsync(Work w, DateTime now, CancellationToken ct)
    {
        var from = DateOnly.FromDateTime(now).AddDays(-2);
        var to = DateOnly.FromDateTime(now).AddDays(2);
        var circles = w.Members.Select(m => m.CircleId).Distinct().ToList();
        var tasks = await w.Db.Items.Include(i => i.List)
            .Where(i => circles.Contains(i.CircleId) && !i.IsDone && i.DueDate != null && i.DueTime != null && i.DueDate >= from && i.DueDate <= to && i.List!.UpdateState != SoftEntity.Deleted)
            .ToListAsync(ct);
        foreach (var task in tasks)
        {
            var id = task.AssigneeId is { } assignee ? w.Members.FirstOrDefault(m => m.Id == assignee)?.PersonId : task.CreateUserId;
            if (id is not { } personId || !w.People.TryGetValue(personId, out var person) || !person.NotifyReminders || !w.Members.Any(m => m.CircleId == task.CircleId && m.PersonId == personId))
            {
                continue;
            }

            var due = Moment(task.DueDate!.Value, task.DueTime!.Value, person.TimeZone);
            if (due > now || now - due > Late || task.RemindedFor == due)
            {
                continue;
            }

            // not through the audit: a reminder is no change of the task
            await w.Db.Items.Where(i => i.Id == task.Id).ExecuteUpdateAsync(s => s.SetProperty(i => i.RemindedFor, due), ct);
            var url = w.Links.GetPathByPage("/Family/Lists/View", values: new { id = task.ListId })!;
            var badge = await DueCountAsync(w.Db, personId, Dates.Today(person.TimeZone), ct);
            await w.Push.SendAsync(personId, () => new PushPayload(task.Text, Text.T("Notify.DueAt", Dates.Time(task.DueTime.Value)) + " · " + task.List!.Name, url, $"task-{task.Id}", badge), ct);
        }
    }

    private static async Task DigestAsync(Work w, DateTime now, CancellationToken ct)
    {
        foreach (var person in w.People.Values.Where(p => p.DigestTime is not null))
        {
            var local = Dates.Local(now, person.TimeZone);
            var today = DateOnly.FromDateTime(local);
            var clock = TimeOnly.FromDateTime(local);
            if (person.LastDigestDate == today || clock < person.DigestTime!.Value || clock - person.DigestTime.Value > DigestLate)
            {
                continue;
            }

            person.LastDigestDate = today;
            await w.Db.SaveChangesAsync(ct);

            var names = new List<string>();
            foreach (var mine in w.Members.Where(m => m.PersonId == person.Id))
            {
                var members = w.Members.Where(m => m.CircleId == mine.CircleId).ToList();
                var events = await w.Db.Events.AsNoTracking().Include(e => e.Members).Include(e => e.Changes)
                    .Where(e => e.CircleId == mine.CircleId && e.StartDate <= today && (e.Rule != null || e.EndDate >= today)
                                && (!e.IsPrivate || e.CreateUserId == person.Id || e.Members.Any(m => m.MemberId == mine.Id)))
                    .AsSplitQuery().ToListAsync(ct);
                names.AddRange(events.SelectMany(e => CalendarService.Occurrences(e, members, today, today))
                    .Where(o => o.Members.Count == 0 || o.Members.Any(m => m.Id == mine.Id))
                    .OrderBy(o => o.StartTime).Select(o => o.StartTime is { } t ? Dates.Time(t) + " " + o.Title : o.Title));
                names.AddRange(Languages.In(LanguageOf(person), () => CalendarService.Birthdays(members, today, today).Select(o => o.Title).ToList()));
            }

            var due = await DueCountAsync(w.Db, person.Id, today, ct);
            if (names.Count == 0 && due == 0)
            {
                continue;
            }

            var url = w.Links.GetPathByPage("/Family/Home")!;
            await w.Push.SendAsync(person.Id, () =>
            {
                var parts = names.Take(4).ToList();
                if (names.Count > 4)
                {
                    parts.Add("…");
                }

                if (due > 0)
                {
                    parts.Add(Text.T(due == 1 ? "Notify.Digest.Task" : "Notify.Digest.Tasks", due));
                }

                return new PushPayload(Text.T("Notify.Digest.Title"), string.Join(", ", parts), url, "digest", due);
            }, ct);
        }
    }

    /// <summary>Tells the others of a circle about a new post.</summary>
    public Task PostedAsync(long circleId, long postId) => BoardAsync(circleId, async (w, ct) =>
    {
        if (await w.Db.Posts.AsNoTracking().Include(p => p.Photos).FirstOrDefaultAsync(p => p.Id == postId, ct) is not { } post)
        {
            return;
        }

        var author = w.Members.FirstOrDefault(m => m.Id == post.AuthorId)?.Name ?? string.Empty;
        await TellAsync(w, w.Members.Where(m => m.Id != post.AuthorId), postId, () => author, () => post.Text.Length > 0 ? Shorten(post.Text) : Text.T(post.Photos.Count == 1 ? "Notify.Photo" : "Notify.Photos", post.Photos.Count), ct);
    });

    /// <summary>Tells the author of the post, and who commented on it before, about a new comment.</summary>
    public Task CommentedAsync(long circleId, long commentId) => BoardAsync(circleId, async (w, ct) =>
    {
        if (await w.Db.Comments.AsNoTracking().FirstOrDefaultAsync(c => c.Id == commentId, ct) is not { } comment)
        {
            return;
        }

        var talking = await w.Db.Comments.Where(c => c.PostId == comment.PostId).Select(c => c.AuthorId).Distinct().ToListAsync(ct);
        talking.AddRange(await w.Db.Posts.Where(p => p.Id == comment.PostId).Select(p => p.AuthorId).ToListAsync(ct));
        var author = w.Members.FirstOrDefault(m => m.Id == comment.AuthorId)?.Name ?? string.Empty;
        await TellAsync(w, w.Members.Where(m => m.Id != comment.AuthorId && talking.Contains(m.Id)), comment.PostId, () => Text.T("Notify.Commented", author), () => Shorten(comment.Text), ct);
    });

    private async Task BoardAsync(long circleId, Func<Work, CancellationToken, Task> work)
    {
        try
        {
            using var scope = scopes.CreateScope();
            if (await PrepareAsync(scope.ServiceProvider, circleId, CancellationToken.None) is { } w)
            {
                await work(w, CancellationToken.None);
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "The people of a circle could not be told about the pin board.");
        }
    }

    private static async Task TellAsync(Work w, IEnumerable<Member> members, long postId, Func<string> title, Func<string> body, CancellationToken ct)
    {
        var url = w.Links.GetPathByPage("/Family/Board/Post", values: new { id = postId })!;
        foreach (var id in members.Select(m => m.PersonId).OfType<long>())
        {
            if (w.People.TryGetValue(id, out var person) && person.NotifyBoard)
            {
                await w.Push.SendAsync(id, () => new PushPayload(title(), body(), url, $"post-{postId}"), ct);
            }
        }
    }

    private static string LanguageOf(Person person) => Languages.IsSupported(person.Language) ? person.Language : Languages.Default;

    private static string Shorten(string text) => text.Length <= 160 ? text : text[..159].TrimEnd() + "…";

    /// <summary>The moment (UTC) a floating date and time stand for in a zone; a time the clock skips (the change to summer time) is taken an hour later.</summary>
    public static DateTime Moment(DateOnly date, TimeOnly time, string? zone)
    {
        var tz = Dates.Zone(zone);
        var local = date.ToDateTime(time, DateTimeKind.Unspecified);
        if (tz.IsInvalidTime(local))
        {
            local = local.AddHours(1);
        }

        return TimeZoneInfo.ConvertTimeToUtc(local, tz);
    }

    /// <summary>The number on the app icon: the open tasks of all circles of a person that are due, theirs and those for nobody.</summary>
    public static Task<int> DueCountAsync(MatFamilyDb db, long personId, DateOnly today, CancellationToken ct = default)
        => db.Items.CountAsync(i => !i.IsDone && i.DueDate != null && i.DueDate <= today && i.List!.UpdateState != SoftEntity.Deleted
                                    && db.Members.Any(m => m.CircleId == i.CircleId && m.PersonId == personId && (i.AssigneeId == null || i.AssigneeId == m.Id)), ct);
}
