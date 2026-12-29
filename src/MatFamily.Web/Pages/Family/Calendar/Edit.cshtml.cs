using System.Globalization;
using MatFamily.Controls;
using MatFamily.Domain.Calendar;
using MatFamily.Localization;
using MatFamily.Services;
using Microsoft.AspNetCore.Mvc;

namespace MatFamily.Pages.Calendar;

/// <summary>A new event, or a change. Of a series the person says what the change is for: this time, this and the later ones, or all.</summary>
public sealed class EditModel(CalendarService calendar) : FamilyPageModel
{
    [BindProperty(SupportsGet = true)] public long? Id { get; set; }

    /// <summary>A new event: the day it starts with. A series: the time that was opened.</summary>
    [BindProperty(SupportsGet = true)] public string? Date { get; set; }

    [BindProperty] public string? Title { get; set; }

    [BindProperty] public bool AllDay { get; set; }

    [BindProperty] public string? StartDate { get; set; }

    [BindProperty] public string? StartTime { get; set; }

    [BindProperty] public string? EndDate { get; set; }

    [BindProperty] public string? EndTime { get; set; }

    [BindProperty] public List<long> MemberIds { get; set; } = [];

    [BindProperty] public string? Location { get; set; }

    [BindProperty] public string? Notes { get; set; }

    /// <summary>"", day, week, month, weekday (the same weekday of the month) or year.</summary>
    [BindProperty] public string? Repeats { get; set; }

    [BindProperty] public int? RepeatEvery { get; set; } = 1;

    [BindProperty] public List<int> RepeatDays { get; set; } = [];

    [BindProperty] public string? RepeatUntil { get; set; }

    [BindProperty] public string? ReminderMinutes { get; set; }

    [BindProperty] public bool IsPrivate { get; set; }

    [BindProperty] public string Scope { get; set; } = nameof(SeriesScope.One);

    public bool IsSeries { get; private set; }

    public bool CanDelete { get; private set; }

    public List<Choice> RepeatChoices { get; private set; } = [];

    public List<Choice> ReminderChoices { get; } =
        [new(string.Empty, FamilyText.ReminderName(null)), .. CalendarService.Reminders.Select(m => new Choice(m.ToString(CultureInfo.InvariantCulture), FamilyText.ReminderName(m)))];

    public List<Choice> Scopes { get; } = [.. Enum.GetNames<SeriesScope>().Select(s => new Choice(s, Text.T("Scope." + s)))];

    public string BackUrl => Id is null ? Url.Page("/Family/Calendar/Index", new { date = Date })! : Url.Page("/Family/Calendar/Event", new { id = Id, date = Date })!;

    public async Task<IActionResult> OnGetAsync()
    {
        if (!Family.CanEdit)
        {
            return RedirectToPage("/Family/Calendar/Index");
        }

        if (Id is { } id)
        {
            if (await calendar.FindAsync(Family, id, HttpContext.RequestAborted) is not { } e)
            {
                return NotFound();
            }

            // the time that was opened, else the first
            var days = e.EndDate.DayNumber - e.StartDate.DayNumber;
            var start = Day(Date) ?? e.StartDate;
            (Title, AllDay, Location, Notes, IsPrivate) = (e.Title, e.StartTime is null, e.Location, e.Notes, e.IsPrivate);
            (StartDate, EndDate) = (Dates.Iso(start), Dates.Iso(start.AddDays(days)));
            StartTime = e.StartTime is { } s ? Dates.Time(s) : "09:00";
            EndTime = e.EndTime is { } t ? Dates.Time(t) : e.StartTime is { } from ? Dates.Time(from) : "10:00";
            MemberIds = [.. e.Members.Select(m => m.MemberId)];
            ReminderMinutes = e.ReminderMinutes?.ToString(CultureInfo.InvariantCulture);
            if (Repeat.Parse(e.Rule) is { } rule)
            {
                Repeats = rule.Unit switch { RepeatUnit.Day => "day", RepeatUnit.Week => "week", RepeatUnit.Year => "year", _ => rule.ByWeekday ? "weekday" : "month" };
                RepeatEvery = rule.Every;
                RepeatDays = [.. (rule.Weekdays ?? []).Select(d => (int)d)];
                RepeatUntil = rule.Until is { } until ? Dates.Iso(until) : null;
            }
        }
        else
        {
            var day = Day(Date) ?? Today;
            var hour = day == Today ? Math.Min(Me.Now.Hour + 1, 22) : 9;
            (StartDate, EndDate) = (Dates.Iso(day), Dates.Iso(day));
            (StartTime, EndTime) = (Dates.Time(new TimeOnly(hour, 0)), Dates.Time(new TimeOnly(hour + 1, 0)));
            ReminderMinutes = "30";
        }

        await ShowAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var start = Day(StartDate, nameof(StartDate));
        if (start is null && ModelState.IsValid)
        {
            ModelState.AddModelError(nameof(StartDate), Text.T("Problem.Required"));
        }

        var input = new EventInput(Title, start ?? Today, AllDay ? null : Time(StartTime, nameof(StartTime)), Day(EndDate, nameof(EndDate)), AllDay ? null : Time(EndTime, nameof(EndTime)),
            Location, Notes, Rule(), IsPrivate, int.TryParse(ReminderMinutes, CultureInfo.InvariantCulture, out var minutes) ? minutes : null, MemberIds);
        if (!ModelState.IsValid)
        {
            await ShowAsync();
            return Page();
        }

        var saved = Id is { } id
            ? await calendar.UpdateAsync(Family, id, Day(Date), Series(), input, HttpContext.RequestAborted)
            : await calendar.CreateAsync(Family, input, HttpContext.RequestAborted);
        if (saved.Problem is { } problem)
        {
            return await RefusedAsync(problem);
        }

        Flash(Named("Common.SavedNamed", saved.Value!.Title));
        return RedirectToPage("/Family/Calendar/Index", new { date = Dates.Iso(input.StartDate) });
    }

    public async Task<IActionResult> OnPostDeleteAsync()
    {
        var problem = Id is { } id ? await calendar.DeleteAsync(Family, id, Day(Date), Series(), HttpContext.RequestAborted) : Problems.Missing;
        return After(problem, RedirectToPage("/Family/Calendar/Index", new { date = Date }), Text.T("Calendar.Deleted"));
    }

    protected override async Task ShowAsync()
    {
        var day = Day(StartDate) ?? Today;
        RepeatChoices =
        [
            new(string.Empty, Text.T("Repeat.None")), new("day", Text.T("Repeat.Unit.Day")), new("week", Text.T("Repeat.Unit.Week")), new("month", Text.T("Repeat.Unit.Month")),
            new("weekday", Text.T("Repeat.Unit.Month") + " " + RepeatText.MonthWeekday(day)), new("year", Text.T("Repeat.Unit.Year")),
        ];
        if (Id is { } id && await calendar.FindAsync(Family, id, HttpContext.RequestAborted) is { } e)
        {
            IsSeries = e.Rule is not null;
            CanDelete = Family.CanDelete(e);
        }
    }

    private SeriesScope Series() => Enum.TryParse<SeriesScope>(Scope, out var scope) ? scope : SeriesScope.One;

    private Repeat? Rule()
    {
        RepeatUnit? unit = Repeats switch { "day" => RepeatUnit.Day, "week" => RepeatUnit.Week, "month" or "weekday" => RepeatUnit.Month, "year" => RepeatUnit.Year, _ => null };
        if (unit is not { } u)
        {
            return null;
        }

        if (RepeatEvery is null or < 1 or > Repeat.MaxEvery)
        {
            ModelState.AddModelError(nameof(RepeatEvery), Text.T("Problem.Range", 1, Repeat.MaxEvery));
        }

        var days = u == RepeatUnit.Week && RepeatDays.Count > 0 ? Repeat.Week.Where(d => RepeatDays.Contains((int)d)).ToList() : null;
        return new Repeat(u, RepeatEvery ?? 1, days, Day(RepeatUntil, nameof(RepeatUntil)), Repeats == "weekday");
    }
}
