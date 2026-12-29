using MatFamily.Data;
using MatFamily.Domain.Calendar;
using Microsoft.EntityFrameworkCore;

namespace MatFamily.Services;

/// <summary>Which days of a series a change is for.</summary>
public enum SeriesScope
{
    One = 1,
    Following = 2,
    All = 3,
}

/// <summary>What a form or an app says about an event. Without <paramref name="StartTime"/> it lasts whole days.</summary>
public sealed record EventInput(
    string? Title,
    DateOnly StartDate,
    TimeOnly? StartTime,
    DateOnly? EndDate,
    TimeOnly? EndTime,
    string? Location,
    string? Notes,
    Repeat? Repeat,
    bool IsPrivate,
    int? ReminderMinutes,
    IReadOnlyList<long> MemberIds);

/// <summary>
/// One time an event takes place, or a birthday (<see cref="EventId"/> null). <see cref="Date"/> is the day the rule names: with the event's id it names this one time.
/// </summary>
public sealed record Occurrence(
    long? EventId,
    DateOnly Date,
    string Title,
    DateOnly Start,
    TimeOnly? StartTime,
    DateOnly End,
    TimeOnly? EndTime,
    string? Location,
    bool Repeats,
    bool IsPrivate,
    IReadOnlyList<Member> Members,
    int? Reminder = null)
{
    public bool IsAllDay => StartTime is null;

    public bool IsBirthday => EventId is null;

    public bool On(DateOnly day) => Start <= day && End >= day;
}

/// <summary>
/// The calendar of a circle. A series is one record with a rule (<see cref="Repeat"/>); a day of it that differs is left out (<see cref="EventChange"/>) and, when it was
/// moved, an event of its own. Birthdays come from the members, nobody types them in.
/// </summary>
public sealed class CalendarService(MatFamilyDb db)
{
    /// <summary>No view asks for more days at once.</summary>
    public const int MaxDays = 400;

    public static IReadOnlyList<int> Reminders { get; } = [0, 10, 30, 60, 120, 1440, 2880, 10080];

    /// <summary>The events the member may see: not the private ones of others it does not take part in.</summary>
    private IQueryable<CalendarEvent> Visible(FamilyContext family)
        => db.Events.Where(e => e.CircleId == family.CircleId
                                && (!e.IsPrivate || e.CreateUserId == family.PersonId || e.Members.Any(m => m.MemberId == family.Me.Id)));

    public Task<CalendarEvent?> FindAsync(FamilyContext family, long id, CancellationToken ct = default)
        => Visible(family).Include(e => e.Members).Include(e => e.Changes).FirstOrDefaultAsync(e => e.Id == id, ct);

    /// <summary>What takes place from <paramref name="from"/> to <paramref name="to"/> (both included), in order; <paramref name="memberId"/>: only what this member takes part in.</summary>
    public async Task<List<Occurrence>> BetweenAsync(FamilyContext family, DateOnly from, DateOnly to, long? memberId = null, CancellationToken ct = default)
    {
        if (to.DayNumber - from.DayNumber > MaxDays)
        {
            to = from.AddDays(MaxDays);
        }

        var events = await Visible(family).AsNoTracking().Include(e => e.Members).Include(e => e.Changes)
            .Where(e => e.StartDate <= to && (e.Rule != null || e.EndDate >= from))
            .AsSplitQuery().ToListAsync(ct);
        var list = events.SelectMany(e => Occurrences(e, family.Members, from, to)).Concat(Birthdays(family.Members, from, to));
        if (memberId is { } only)
        {
            list = list.Where(o => o.Members.Count == 0 || o.Members.Any(m => m.Id == only));
        }

        return [.. list.OrderBy(o => o.Start).ThenBy(o => o.StartTime is not null).ThenBy(o => o.StartTime).ThenBy(o => o.Title, StringComparer.CurrentCultureIgnoreCase)];
    }

    /// <summary>The times of one event in a period (<see cref="CalendarEvent.Members"/> and <see cref="CalendarEvent.Changes"/> are loaded).</summary>
    public static IEnumerable<Occurrence> Occurrences(CalendarEvent e, IReadOnlyList<Member> members, DateOnly from, DateOnly to)
    {
        var length = Math.Max(0, e.EndDate.DayNumber - e.StartDate.DayNumber);
        var who = members.Where(m => e.Members.Any(x => x.MemberId == m.Id)).ToList();
        Occurrence At(DateOnly day) => new(e.Id, day, e.Title, day, e.StartTime, day.AddDays(length), e.EndTime, e.Location, e.Rule is not null, e.IsPrivate, who, e.ReminderMinutes);

        if (Repeat.Parse(e.Rule) is not { } rule)
        {
            if (e.StartDate <= to && e.EndDate >= from)
            {
                yield return At(e.StartDate);
            }

            yield break;
        }

        var left = e.Changes.Select(c => c.Date).ToHashSet();
        var first = from.DayNumber > length ? from.AddDays(-length) : DateOnly.MinValue;
        foreach (var day in rule.Between(e.StartDate, first, to))
        {
            if (!left.Contains(day))
            {
                yield return At(day);
            }
        }
    }

    /// <summary>The birthdays of the members; the title carries the age.</summary>
    public static IEnumerable<Occurrence> Birthdays(IReadOnlyList<Member> members, DateOnly from, DateOnly to)
    {
        foreach (var member in members)
        {
            if (member.Birthday is not { } born)
            {
                continue;
            }

            foreach (var day in new Repeat(RepeatUnit.Year).Between(born, from, to).Where(d => d.Year > born.Year))
            {
                var title = Localization.Text.T("Calendar.Birthday", member.Name, day.Year - born.Year);
                yield return new Occurrence(null, day, title, day, null, day, null, null, true, false, [member]);
            }
        }
    }

    public async Task<Outcome<CalendarEvent>> CreateAsync(FamilyContext family, EventInput input, CancellationToken ct = default)
    {
        if (!family.CanEdit)
        {
            return Problems.Denied;
        }

        if (Check(input) is { } problem)
        {
            return problem;
        }

        var e = new CalendarEvent { CircleId = family.CircleId };
        Fill(family, e, input);
        db.Events.Add(e);
        await db.SaveChangesAsync(ct);
        return e;
    }

    /// <summary>
    /// Changes an event. For a series, <paramref name="date"/> names the time that was opened and <paramref name="scope"/> what the change is for: only this time (it becomes
    /// an event of its own), this and the following ones (the series ends before, a new one begins), or all.
    /// </summary>
    public async Task<Outcome<CalendarEvent>> UpdateAsync(FamilyContext family, long id, DateOnly? date, SeriesScope scope, EventInput input, CancellationToken ct = default)
    {
        if (await FindAsync(family, id, ct) is not { } e)
        {
            return Problems.Missing;
        }

        if (!family.CanEdit)
        {
            return Problems.Denied;
        }

        if (Check(input) is { } problem)
        {
            return problem;
        }

        var rule = Repeat.Parse(e.Rule);
        var day = date ?? e.StartDate;
        if (rule is null || (scope == SeriesScope.Following && day <= e.StartDate))
        {
            scope = SeriesScope.All;
        }
        else if (scope != SeriesScope.All && !IsTime(e, rule, day))
        {
            return Problems.Missing;
        }

        switch (scope)
        {
            case SeriesScope.One:
            {
                var single = new CalendarEvent { CircleId = family.CircleId };
                Fill(family, single, input with { Repeat = null });
                db.Events.Add(single);
                await using var transaction = await db.Database.BeginTransactionAsync(ct);
                await db.SaveChangesAsync(ct);
                e.Changes.Add(new EventChange { EventId = e.Id, Date = day, MovedToId = single.Id });
                Touch(e);
                await db.SaveChangesAsync(ct);
                await transaction.CommitAsync(ct);
                return single;
            }

            case SeriesScope.Following:
            {
                var next = new CalendarEvent { CircleId = family.CircleId };
                Fill(family, next, input);
                var shift = next.StartDate.DayNumber - day.DayNumber;
                foreach (var change in e.Changes.Where(c => c.Date >= day).ToList())
                {
                    e.Changes.Remove(change);
                    db.EventChanges.Remove(change);
                    if (next.Rule is not null)
                    {
                        next.Changes.Add(new EventChange { Date = change.Date.AddDays(shift), MovedToId = change.MovedToId });
                    }
                }

                e.Rule = (rule! with { Until = day.AddDays(-1) }).ToRule();
                db.Events.Add(next);
                await db.SaveChangesAsync(ct);
                return next;
            }

            default:
            {
                // the form shows the time that was opened: what moved there moves the whole series by as much
                var shift = rule is null ? 0 : input.StartDate.DayNumber - day.DayNumber;
                var length = Math.Max(0, (input.EndDate ?? input.StartDate).DayNumber - input.StartDate.DayNumber);
                var first = rule is null || input.Repeat is null ? input.StartDate : e.StartDate.AddDays(shift);
                var repeat = input.Repeat;
                if (shift != 0 && repeat is { Unit: RepeatUnit.Week, Weekdays: { Count: 1 } days } && rule is not null && days[0] == day.DayOfWeek)
                {
                    repeat = repeat with { Weekdays = [input.StartDate.DayOfWeek] };
                }

                Fill(family, e, input with { StartDate = first, EndDate = first.AddDays(length), Repeat = repeat });
                foreach (var change in e.Changes.ToList())
                {
                    if (e.Rule is null)
                    {
                        db.EventChanges.Remove(change);
                    }
                    else if (shift != 0)
                    {
                        change.Date = change.Date.AddDays(shift);
                    }
                }

                Touch(e);
                await db.SaveChangesAsync(ct);
                return e;
            }
        }
    }

    /// <summary>Deletes an event, or of a series: only this time, this and the following ones, or all.</summary>
    public async Task<Problem?> DeleteAsync(FamilyContext family, long id, DateOnly? date, SeriesScope scope, CancellationToken ct = default)
    {
        if (await FindAsync(family, id, ct) is not { } e)
        {
            return Problems.Missing;
        }

        if (!family.CanDelete(e))
        {
            return Problems.Denied;
        }

        var rule = Repeat.Parse(e.Rule);
        var day = date ?? e.StartDate;
        if (rule is null || scope == SeriesScope.All || (scope == SeriesScope.Following && day <= e.StartDate))
        {
            await RemoveMovedAsync(e, DateOnly.MinValue, ct);
            db.Events.Remove(e);
        }
        else if (!IsTime(e, rule, day))
        {
            return Problems.Missing;
        }
        else if (scope == SeriesScope.One)
        {
            e.Changes.Add(new EventChange { EventId = e.Id, Date = day });
            Touch(e);
        }
        else
        {
            await RemoveMovedAsync(e, day, ct);
            e.Rule = (rule with { Until = day.AddDays(-1) }).ToRule();
        }

        await db.SaveChangesAsync(ct);
        return null;
    }

    /// <summary>The days that were moved are events of their own; they go with the part of the series they come from.</summary>
    private async Task RemoveMovedAsync(CalendarEvent e, DateOnly from, CancellationToken ct)
    {
        var moved = e.Changes.Where(c => c.Date >= from && c.MovedToId is not null).Select(c => c.MovedToId!.Value).ToList();
        if (moved.Count > 0)
        {
            db.Events.RemoveRange(await db.Events.Where(x => x.CircleId == e.CircleId && moved.Contains(x.Id)).ToListAsync(ct));
        }
    }

    private static bool IsTime(CalendarEvent e, Repeat rule, DateOnly day) => rule.IsOn(e.StartDate, day) && e.Changes.All(c => c.Date != day);

    /// <summary>Only its members or left-out days changed: the event itself counts as changed too (its audit columns, the open windows).</summary>
    private void Touch(CalendarEvent e) => db.Entry(e).Property(x => x.UpdateDate).IsModified = true;

    private static Problem? Check(EventInput input)
    {
        if (CircleService.Check("Title", (input.Title ?? string.Empty).Trim(), 200) is { } title)
        {
            return title;
        }

        if (input.Location?.Trim().Length > 200)
        {
            return Problems.At("Location", "Problem.TooLong", 200);
        }

        if (input.Notes?.Length > 5000)
        {
            return Problems.At("Notes", "Problem.TooLong", 5000);
        }

        if (input.StartDate.Year is < 1900 or > 2200)
        {
            return Problems.At("StartDate", "Problem.Date");
        }

        var end = input.EndDate ?? input.StartDate;
        if (end < input.StartDate || end.DayNumber - input.StartDate.DayNumber > 366)
        {
            return Problems.At("EndDate", "Calendar.EndBeforeStart");
        }

        if (input.StartTime is { } start && input.EndTime is { } stop && end == input.StartDate && stop < start)
        {
            return Problems.At("EndTime", "Calendar.EndBeforeStart");
        }

        if (input.Repeat?.Until is { } until && until < input.StartDate)
        {
            return Problems.At("RepeatUntil", "Calendar.EndBeforeStart");
        }

        return input.ReminderMinutes is < 0 or > 40320 ? Problems.At("ReminderMinutes", "Problem.Choice") : null;
    }

    private void Fill(FamilyContext family, CalendarEvent e, EventInput input)
    {
        e.Title = input.Title!.Trim();
        e.StartDate = input.StartDate;
        e.StartTime = input.StartTime;
        e.EndDate = input.EndDate ?? input.StartDate;
        e.EndTime = input.StartTime is null ? null : input.EndTime;
        e.Location = Blank(input.Location);
        e.Notes = Blank(input.Notes);
        e.Rule = input.Repeat?.ToRule();
        e.IsPrivate = input.IsPrivate;
        e.ReminderMinutes = input.ReminderMinutes;
        var who = family.OnlyMembers(input.MemberIds);
        foreach (var gone in e.Members.Where(m => !who.Contains(m.MemberId)).ToList())
        {
            e.Members.Remove(gone);
        }

        foreach (var id in who.Where(id => e.Members.All(m => m.MemberId != id)))
        {
            e.Members.Add(new EventMember { MemberId = id });
        }
    }

    internal static string? Blank(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
