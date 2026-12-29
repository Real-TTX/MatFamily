using System.Globalization;

namespace MatFamily.Domain.Calendar;

/// <summary>The unit of a repetition.</summary>
public enum RepeatUnit
{
    Day = 1,
    Week = 2,
    Month = 3,
    Year = 4,
}

/// <summary>
/// How an event, a task or a timetable repeats: every <paramref name="Every"/> units, in weeks on certain days, until a last day or for ever. A small and strict part
/// of iCalendar's RRULE: <see cref="ToRule"/> writes it (the database, the app API and the calendar feed hold this text), <see cref="Parse"/> reads it.
/// </summary>
/// <param name="Unit">Day, week, month or year.</param>
/// <param name="Every">1 to 99.</param>
/// <param name="Weekdays">The days of a weekly repetition; empty = the day of the start. Ignored for the other units.</param>
/// <param name="Until">The last day an occurrence may start on; null = no end.</param>
/// <param name="ByWeekday">Monthly: the same weekday of the same week of the month ("the 2nd Tuesday", the 5th = the last) instead of the same day of the month.</param>
public sealed record Repeat(RepeatUnit Unit, int Every = 1, IReadOnlyList<DayOfWeek>? Weekdays = null, DateOnly? Until = null, bool ByWeekday = false)
{
    public const int MaxEvery = 99;

    /// <summary>No walk through a series looks at more steps than this (a daily series over more than 100 years).</summary>
    private const int MaxSteps = 40000;

    private static readonly string[] Codes = ["SU", "MO", "TU", "WE", "TH", "FR", "SA"];

    /// <summary>The days of the week in the order of a German week.</summary>
    public static IReadOnlyList<DayOfWeek> Week { get; } =
        [DayOfWeek.Monday, DayOfWeek.Tuesday, DayOfWeek.Wednesday, DayOfWeek.Thursday, DayOfWeek.Friday, DayOfWeek.Saturday, DayOfWeek.Sunday];

    /// <summary>The first days of the occurrences that start in <paramref name="from"/>..<paramref name="to"/> (both included), in order.</summary>
    public IEnumerable<DateOnly> Between(DateOnly start, DateOnly from, DateOnly to)
    {
        var last = Until is { } until && until < to ? until : to;
        foreach (var day in All(start, from))
        {
            if (day > last)
            {
                yield break;
            }

            if (day >= from)
            {
                yield return day;
            }
        }
    }

    /// <summary>The first occurrence after <paramref name="after"/>; null when the series is over.</summary>
    public DateOnly? Next(DateOnly start, DateOnly after)
    {
        foreach (var day in All(start, after))
        {
            if (Until is { } until && day > until)
            {
                return null;
            }

            if (day > after)
            {
                return day;
            }
        }

        return null;
    }

    /// <summary>Whether the series has an occurrence that starts on <paramref name="day"/>.</summary>
    public bool IsOn(DateOnly start, DateOnly day) => Between(start, day, day).Any();

    /// <summary>
    /// Every occurrence from the start on without the end, but not one by one from the start when <paramref name="near"/> is far away: the walk begins a step before it.
    /// The start is always an occurrence, also when it is on none of the weekdays (as in iCalendar).
    /// </summary>
    private IEnumerable<DateOnly> All(DateOnly start, DateOnly near)
    {
        var every = Math.Clamp(Every, 1, MaxEvery);
        yield return start;
        switch (Unit)
        {
            case RepeatUnit.Day:
            {
                var skip = Math.Max(0, ((near.DayNumber - start.DayNumber) / every) - 1);
                for (var i = Math.Max(1, skip); i < skip + MaxSteps; i++)
                {
                    if (Add(start, (long)i * every) is not { } day)
                    {
                        yield break;
                    }

                    yield return day;
                }

                break;
            }

            case RepeatUnit.Week:
            {
                var days = Weekdays is { Count: > 0 } ? Weekdays.Distinct().Select(Offset).Order().ToArray() : [Offset(start.DayOfWeek)];
                var monday = start.AddDays(-Offset(start.DayOfWeek));
                var skip = Math.Max(0, ((near.DayNumber - monday.DayNumber) / (7 * every)) - 1);
                for (var i = skip; i < skip + MaxSteps; i++)
                {
                    foreach (var offset in days)
                    {
                        if (Add(monday, ((long)i * 7 * every) + offset) is not { } day)
                        {
                            yield break;
                        }

                        if (day > start)
                        {
                            yield return day;
                        }
                    }
                }

                break;
            }

            default:
            {
                var step = Unit == RepeatUnit.Year ? 12 * every : every;
                var months = ((near.Year - start.Year) * 12) + near.Month - start.Month;
                var skip = Math.Max(0, (months / step) - 1);
                for (var i = Math.Max(1, skip); i < skip + MaxSteps; i++)
                {
                    var month = (start.Year * 12L) + start.Month - 1 + ((long)i * step);
                    if (month / 12 > 9999)
                    {
                        yield break;
                    }

                    if (InMonth(start, (int)(month / 12), (int)(month % 12) + 1) is { } day)
                    {
                        yield return day;
                    }
                }

                break;
            }
        }
    }

    /// <summary>
    /// The occurrence of a month: the same day (the 31st in a shorter month is its last day; 29 February is the 28th in other years), or with
    /// <see cref="ByWeekday"/> the same weekday of the same week (a start in the 5th week means the last one of the month).
    /// </summary>
    private DateOnly? InMonth(DateOnly start, int year, int month)
    {
        var length = DateTime.DaysInMonth(year, month);
        if (!ByWeekday || Unit != RepeatUnit.Month)
        {
            return new DateOnly(year, month, Math.Min(start.Day, length));
        }

        var week = (start.Day - 1) / 7;
        var first = new DateOnly(year, month, 1);
        var day = 1 + ((((int)start.DayOfWeek - (int)first.DayOfWeek) + 7) % 7) + (week * 7);
        while (day > length)
        {
            day -= 7;
        }

        return new DateOnly(year, month, day);
    }

    /// <summary>The rule as text, e.g. <c>FREQ=WEEKLY;INTERVAL=2;BYDAY=MO,TH;UNTIL=20270131</c>.</summary>
    public string ToRule()
    {
        var parts = new List<string> { "FREQ=" + Unit switch { RepeatUnit.Day => "DAILY", RepeatUnit.Week => "WEEKLY", RepeatUnit.Month => "MONTHLY", _ => "YEARLY" } };
        if (Every > 1)
        {
            parts.Add("INTERVAL=" + Every.ToString(CultureInfo.InvariantCulture));
        }

        if (Unit == RepeatUnit.Week && Weekdays is { Count: > 0 })
        {
            parts.Add("BYDAY=" + string.Join(',', Weekdays.Distinct().OrderBy(Offset).Select(d => Codes[(int)d])));
        }

        if (Unit == RepeatUnit.Month && ByWeekday)
        {
            parts.Add("X-BYWEEKDAY=1");
        }

        if (Until is { } until)
        {
            parts.Add("UNTIL=" + until.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
        }

        return string.Join(';', parts);
    }

    /// <summary>Reads what <see cref="ToRule"/> wrote; null for an empty text and for anything that is not exactly such a rule.</summary>
    public static Repeat? Parse(string? rule)
    {
        if (string.IsNullOrWhiteSpace(rule))
        {
            return null;
        }

        RepeatUnit? unit = null;
        var every = 1;
        List<DayOfWeek>? days = null;
        DateOnly? until = null;
        var byWeekday = false;
        foreach (var part in rule.Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var at = part.IndexOf('=');
            if (at <= 0)
            {
                return null;
            }

            var value = part[(at + 1)..];
            switch (part[..at].ToUpperInvariant())
            {
                case "FREQ":
                    unit = value.ToUpperInvariant() switch
                    {
                        "DAILY" => RepeatUnit.Day,
                        "WEEKLY" => RepeatUnit.Week,
                        "MONTHLY" => RepeatUnit.Month,
                        "YEARLY" => RepeatUnit.Year,
                        _ => null,
                    };
                    break;
                case "INTERVAL":
                    if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out every) || every is < 1 or > MaxEvery)
                    {
                        return null;
                    }

                    break;
                case "BYDAY":
                    days = [];
                    foreach (var code in value.Split(','))
                    {
                        var index = Array.IndexOf(Codes, code.Trim().ToUpperInvariant());
                        if (index < 0)
                        {
                            return null;
                        }

                        days.Add((DayOfWeek)index);
                    }

                    break;
                case "X-BYWEEKDAY":
                    byWeekday = value == "1";
                    break;
                case "UNTIL":
                    if (!DateOnly.TryParseExact(value.Length >= 8 ? value[..8] : value, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end))
                    {
                        return null;
                    }

                    until = end;
                    break;
                default:
                    return null;
            }
        }

        return unit is { } u ? new Repeat(u, every, u == RepeatUnit.Week ? days : null, until, u == RepeatUnit.Month && byWeekday) : null;
    }

    /// <summary>Two rules are the same when they mean the same (the list of weekdays by its days, not by its object).</summary>
    public bool Equals(Repeat? other) => other is not null && ToRule() == other.ToRule();

    public override int GetHashCode() => ToRule().GetHashCode(StringComparison.Ordinal);

    /// <summary>0 = Monday … 6 = Sunday.</summary>
    private static int Offset(DayOfWeek day) => ((int)day + 6) % 7;

    private static DateOnly? Add(DateOnly day, long days)
        => day.DayNumber + days <= DateOnly.MaxValue.DayNumber ? DateOnly.FromDayNumber((int)(day.DayNumber + days)) : null;
}
