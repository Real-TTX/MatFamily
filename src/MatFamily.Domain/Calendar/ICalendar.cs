using System.Globalization;
using System.Text;

namespace MatFamily.Domain.Calendar;

/// <summary>An event for the calendar feed.</summary>
/// <param name="Uid">Unique and always the same for the event.</param>
/// <param name="LeftOut">The days of a series that do not take place.</param>
/// <param name="Changed">When it was changed last (UTC).</param>
public sealed record FeedEvent(
    string Uid,
    string Title,
    DateOnly StartDate,
    TimeOnly? StartTime,
    DateOnly EndDate,
    TimeOnly? EndTime,
    string? Location,
    string? Notes,
    Repeat? Repeat,
    IReadOnlyCollection<DateOnly> LeftOut,
    DateTime Changed);

/// <summary>
/// Writes iCalendar (RFC 5545) for the calendar apps that subscribe to MatFamily. Times are "floating" (no zone): eight o'clock is eight o'clock for everybody, as in the app.
/// A rule is written so that a calendar comes to the same days as <see cref="Repeat"/>: the 31st falls on the last day of a shorter month, where iCalendar alone would skip it.
/// </summary>
public static class ICalendar
{
    private static readonly string[] Codes = ["SU", "MO", "TU", "WE", "TH", "FR", "SA"];

    public static string Write(string name, IEnumerable<FeedEvent> events)
    {
        var sb = new StringBuilder();
        Line(sb, "BEGIN:VCALENDAR");
        Line(sb, "VERSION:2.0");
        Line(sb, "PRODID:-//MatFamily//Calendar//EN");
        Line(sb, "CALSCALE:GREGORIAN");
        Line(sb, "METHOD:PUBLISH");
        Line(sb, "X-WR-CALNAME:" + Text(name));
        Line(sb, "REFRESH-INTERVAL;VALUE=DURATION:PT1H");
        Line(sb, "X-PUBLISHED-TTL:PT1H");
        foreach (var e in events)
        {
            Line(sb, "BEGIN:VEVENT");
            Line(sb, "UID:" + Text(e.Uid));
            Line(sb, "DTSTAMP:" + e.Changed.ToString("yyyyMMdd'T'HHmmss'Z'", CultureInfo.InvariantCulture));
            if (e.StartTime is { } start)
            {
                Line(sb, "DTSTART:" + Moment(e.StartDate, start));
                if (e.EndTime is { } end)
                {
                    Line(sb, "DTEND:" + Moment(e.EndDate, end));
                }
                else if (e.EndDate > e.StartDate)
                {
                    Line(sb, "DTEND:" + Moment(e.EndDate, new TimeOnly(23, 59)));
                }
            }
            else
            {
                Line(sb, "DTSTART;VALUE=DATE:" + Day(e.StartDate));
                Line(sb, "DTEND;VALUE=DATE:" + Day(e.EndDate.AddDays(1))); // iCalendar names the day after
            }

            if (e.Repeat is { } rule)
            {
                Line(sb, "RRULE:" + Rule(rule, e.StartDate, e.StartTime is not null));
                foreach (var day in e.LeftOut.Order())
                {
                    Line(sb, e.StartTime is { } time ? "EXDATE:" + Moment(day, time) : "EXDATE;VALUE=DATE:" + Day(day));
                }
            }

            Line(sb, "SUMMARY:" + Text(e.Title));
            if (!string.IsNullOrEmpty(e.Location))
            {
                Line(sb, "LOCATION:" + Text(e.Location));
            }

            if (!string.IsNullOrEmpty(e.Notes))
            {
                Line(sb, "DESCRIPTION:" + Text(e.Notes));
            }

            Line(sb, "END:VEVENT");
        }

        Line(sb, "END:VCALENDAR");
        return sb.ToString();
    }

    /// <summary>The rule in plain iCalendar for a series that starts on <paramref name="start"/>.</summary>
    public static string Rule(Repeat rule, DateOnly start, bool timed)
    {
        var parts = new List<string> { "FREQ=" + rule.Unit switch { RepeatUnit.Day => "DAILY", RepeatUnit.Week => "WEEKLY", RepeatUnit.Month => "MONTHLY", _ => "YEARLY" } };
        if (rule.Every > 1)
        {
            parts.Add("INTERVAL=" + rule.Every.ToString(CultureInfo.InvariantCulture));
        }

        switch (rule.Unit)
        {
            case RepeatUnit.Week:
                parts.Add("WKST=MO");
                if (rule.Weekdays is { Count: > 0 } days)
                {
                    parts.Add("BYDAY=" + string.Join(',', Repeat.Week.Where(days.Contains).Select(d => Codes[(int)d])));
                }

                break;
            case RepeatUnit.Month when rule.ByWeekday:
                var week = ((start.Day - 1) / 7) + 1;
                parts.Add("BYDAY=" + (week == 5 ? "-1" : week.ToString(CultureInfo.InvariantCulture)) + Codes[(int)start.DayOfWeek]);
                break;
            case RepeatUnit.Month when start.Day > 28:
                parts.Add("BYMONTHDAY=" + string.Join(',', Enumerable.Range(28, start.Day - 27)));
                parts.Add("BYSETPOS=-1");
                break;
            case RepeatUnit.Year when start is { Month: 2, Day: 29 }:
                parts.Add("BYMONTH=2");
                parts.Add("BYMONTHDAY=28,29");
                parts.Add("BYSETPOS=-1");
                break;
        }

        if (rule.Until is { } until)
        {
            parts.Add("UNTIL=" + Day(until) + (timed ? "T235959" : string.Empty));
        }

        return string.Join(';', parts);
    }

    private static string Day(DateOnly day) => day.ToString("yyyyMMdd", CultureInfo.InvariantCulture);

    private static string Moment(DateOnly day, TimeOnly time) => Day(day) + "T" + time.ToString("HHmmss", CultureInfo.InvariantCulture);

    private static string Text(string text)
        => text.ReplaceLineEndings("\n").Replace("\\", "\\\\").Replace(";", "\\;").Replace(",", "\\,").Replace("\n", "\\n");

    /// <summary>A line ends with CRLF and is folded after 75 bytes, never inside a character.</summary>
    private static void Line(StringBuilder sb, string line)
    {
        var bytes = 0;
        foreach (var rune in line.EnumerateRunes())
        {
            if (bytes + rune.Utf8SequenceLength > 74)
            {
                sb.Append("\r\n ");
                bytes = 1;
            }

            sb.Append(rune.ToString());
            bytes += rune.Utf8SequenceLength;
        }

        sb.Append("\r\n");
    }
}
