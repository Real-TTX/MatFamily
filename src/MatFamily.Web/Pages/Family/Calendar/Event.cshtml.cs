using MatFamily.Data;
using MatFamily.Services;
using Microsoft.AspNetCore.Mvc;

namespace MatFamily.Pages.Calendar;

/// <summary>An event as it is to be read: when, who, where, the note; of a series the time that was opened.</summary>
public sealed class EventModel(CalendarService calendar) : FamilyPageModel
{
    public CalendarEvent Event { get; private set; } = null!;

    /// <summary>The time of the series the page is about (a series without a day in the address: the next one).</summary>
    public Occurrence Occurrence { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync(long id, string? date)
    {
        if (await calendar.FindAsync(Family, id, HttpContext.RequestAborted) is not { } e)
        {
            return NotFound();
        }

        var day = Day(date) ?? (Today > e.StartDate ? Today : e.StartDate);
        var times = CalendarService.Occurrences(e, Family.Members, day, day.AddDays(CalendarService.MaxDays)).ToList();
        if ((times.FirstOrDefault(o => o.Date == day) ?? times.FirstOrDefault() ?? CalendarService.Occurrences(e, Family.Members, e.StartDate, e.EndDate).FirstOrDefault()) is not { } occurrence)
        {
            return RedirectToPage("/Family/Calendar/Index", new { date = Dates.Iso(day) });
        }

        Event = e;
        Occurrence = occurrence;
        return Page();
    }
}
