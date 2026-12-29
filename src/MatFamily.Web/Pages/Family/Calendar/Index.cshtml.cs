using System.Globalization;
using MatFamily.Data;
using MatFamily.Localization;
using MatFamily.Services;
using Microsoft.AspNetCore.Mvc;

namespace MatFamily.Pages.Calendar;

/// <summary>One line in a day of the calendar: an event, a birthday, or a task that is due; <paramref name="Begin"/> is all a cell of the month has room for.</summary>
public sealed record CalendarEntry(string Title, string When, string Begin, string Color, string Url, string? Icon, IReadOnlyList<Member> Members);

public sealed record CalendarDay(DateOnly Date, bool Outside, IReadOnlyList<CalendarEntry> Entries);

/// <summary>
/// The calendar: a month, a week, or the days ahead that have something. The view stays as chosen (cookie), the period and the person are in the address, so Back works.
/// Everything is drawn by the server; the colours are the people's.
/// </summary>
public sealed class IndexModel(CalendarService calendar, ListService lists) : FamilyPageModel
{
    public const string Cookie = "mf-cal";
    public const int AgendaDays = 30;

    public string View { get; private set; } = "month";

    /// <summary>The day the view is around, and the day whose entries a phone lists under the month.</summary>
    public DateOnly Date { get; private set; }

    public long? Member { get; private set; }

    public DateOnly From { get; private set; }

    public DateOnly To { get; private set; }

    public List<CalendarDay> Days { get; } = [];

    public CalendarDay? Chosen => Days.FirstOrDefault(d => d.Date == Date);

    public string PeriodName => View switch
    {
        "month" => Dates.MonthYear(Date),
        "week" => Text.T("Calendar.Week", ISOWeek.GetWeekOfYear(From.ToDateTime(TimeOnly.MinValue))),
        _ => Dates.DayMonth(From) + " – " + Dates.DayMonth(To),
    };

    public DateOnly Previous => View switch { "month" => Date.AddDays(1 - Date.Day).AddMonths(-1), "week" => Date.AddDays(-7), _ => Date.AddDays(-AgendaDays) };

    public DateOnly Next => View switch { "month" => Date.AddDays(1 - Date.Day).AddMonths(1), "week" => Date.AddDays(7), _ => Date.AddDays(AgendaDays) };

    public string Link(DateOnly date, string? view = null, long? member = -1)
        => Url.Page("/Family/Calendar/Index", new { date = Dates.Iso(date), view, member = member == -1 ? Member : member })!;

    public async Task OnGetAsync(string? view, string? date, long? member)
    {
        View = (view ?? Request.Cookies[Cookie]) is "week" or "agenda" or "month" ? view ?? Request.Cookies[Cookie]! : "month";
        if (view is not null)
        {
            Response.Cookies.Append(Cookie, View, new CookieOptions { MaxAge = TimeSpan.FromDays(400), HttpOnly = true, SameSite = SameSiteMode.Lax, Secure = Request.IsHttps, IsEssential = true });
        }

        // no year of the address may leave the calendar .NET knows
        Date = Day(date) is { Year: > 1900 and < 9000 } day ? day : Today;
        Member = Family.Member(member)?.Id;
        (From, To) = View switch
        {
            "month" => (Monday(Date.AddDays(1 - Date.Day)), Monday(Date.AddDays(1 - Date.Day).AddMonths(1).AddDays(-1)).AddDays(6)),
            "week" => (Monday(Date), Monday(Date).AddDays(6)),
            _ => (Date, Date.AddDays(AgendaDays - 1)),
        };

        var events = await calendar.BetweenAsync(Family, From, To, Member, HttpContext.RequestAborted);
        var tasks = (await lists.DueAsync(Family, To, Member, HttpContext.RequestAborted)).Where(t => t.DueDate >= From).ToLookup(t => t.DueDate!.Value);
        for (var d = From; d <= To; d = d.AddDays(1))
        {
            // the whole day first, then by time, at the end the tasks that are only due on that day
            var entries = events.Where(o => o.On(d)).Select(o => (At: Begin(o, d), Entry: Entry(o, d)))
                .Concat(tasks[d].Select(t => (At: t.DueTime?.Ticks ?? long.MaxValue, Entry: Entry(t))))
                .OrderBy(x => x.At).Select(x => x.Entry).ToList();
            if (View != "agenda" || entries.Count > 0)
            {
                Days.Add(new CalendarDay(d, View == "month" && d.Month != Date.Month, entries));
            }
        }
    }

    /// <summary>Where an event stands among those of a day: at its time on the day it begins, else at the top.</summary>
    private static long Begin(Occurrence o, DateOnly day) => o.Start == day && o.StartTime is { } time ? time.Ticks : -1;

    private CalendarEntry Entry(Occurrence o, DateOnly day) => new(
        o.Title,
        o.IsAllDay || (o.Start != day && o.End != day) ? string.Empty : FamilyText.When(o, day),
        o.Start == day && o.StartTime is { } start ? Dates.Time(start) : string.Empty,
        o.Members.Count == 1 ? o.Members[0].Color : Family.Circle.Color,
        o.EventId is { } id ? Url.Page("/Family/Calendar/Event", new { id, date = Dates.Iso(o.Date) })! : Link(day),
        o.IsBirthday ? "gift" : null,
        o.Members);

    private CalendarEntry Entry(ListItem t) => new(
        t.Text,
        t.DueTime is { } time ? Dates.Time(time) : string.Empty,
        t.DueTime is { } at ? Dates.Time(at) : string.Empty,
        Family.Who(t.AssigneeId)?.Color ?? Family.Circle.Color,
        Url.Page("/Family/Lists/Item", new { id = t.Id, returnUrl = Here })!,
        "square",
        Family.Who(t.AssigneeId) is { } who ? [who] : []);

    private static DateOnly Monday(DateOnly day) => day.AddDays(-(((int)day.DayOfWeek + 6) % 7));
}
