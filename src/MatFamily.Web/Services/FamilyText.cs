using MatFamily.Data;
using MatFamily.Domain.Calendar;
using MatFamily.Domain.Shopping;
using MatFamily.Localization;

namespace MatFamily.Services;

/// <summary>The words for the values of the family: roles, kinds, groups of the shop.</summary>
public static class FamilyText
{
    public static string RoleName(MemberRole role) => Text.T("Role." + role);

    public static string KindName(ListKind kind) => Text.T("ListKind." + kind);

    public static string KindIcon(ListKind kind) => kind switch { ListKind.Shopping => "cart", ListKind.Tasks => "check-square", _ => "list" };

    public static string AisleName(Aisle aisle) => Text.T("Aisle." + aisle);

    public static string MealName(MealKind kind) => Text.T("Meal." + kind);

    /// <summary>What there is to eat: the recipe, and what was noted with it.</summary>
    public static string MealTitle(Meal meal) => meal.Recipe is { } recipe ? (meal.Text.Length > 0 ? recipe.Name + " · " + meal.Text : recipe.Name) : meal.Text;

    public static string ReminderName(int? minutes) => minutes switch
    {
        null => Text.T("Reminder.None"),
        0 => Text.T("Reminder.AtStart"),
        < 60 => Text.T("Reminder.Minutes", minutes),
        60 => Text.T("Reminder.Hour"),
        < 1440 => Text.T("Reminder.Hours", minutes / 60),
        1440 => Text.T("Reminder.Day"),
        10080 => Text.T("Reminder.Week"),
        _ => Text.T("Reminder.Days", minutes / 1440),
    };

    /// <summary>"09:00–10:30", "ganztägig", or empty for a birthday.</summary>
    public static string When(Occurrence o)
        => o.IsBirthday ? string.Empty
            : o.StartTime is not { } start ? Text.T("Calendar.AllDay")
            : o.EndTime is { } end && o.End == o.Start && end != start ? Dates.Time(start) + "–" + Dates.Time(end) : Dates.Time(start);

    /// <summary>The time on one of the days of an event that lasts longer: "from 18:00", "until 12:00".</summary>
    public static string When(Occurrence o, DateOnly day)
    {
        if (o.Start == o.End)
        {
            return When(o);
        }

        return o.StartTime is { } start && day == o.Start ? Text.T("Calendar.From", Dates.Time(start))
            : o.EndTime is { } end && day == o.End ? Text.T("Calendar.Until", Dates.Time(end))
            : Text.T("Calendar.AllDay");
    }
}

/// <summary>A repetition in words: "every 2 weeks on Mon, Thu until 31 Jan 2027".</summary>
public static class RepeatText
{
    public static string? Of(string? rule, DateOnly? start) => Repeat.Parse(rule) is { } r ? Of(r, start) : null;

    public static string Of(Repeat r, DateOnly? start)
    {
        var text = r.Every == 1 ? Text.T("Repeat.Every." + r.Unit) : Text.T("Repeat.EveryN." + r.Unit, r.Every);
        if (r.Unit == RepeatUnit.Week && r.Weekdays is { Count: > 0 } days)
        {
            text += " " + Text.T("Repeat.On", string.Join(", ", Repeat.Week.Where(days.Contains).Select(d => Domain.Texts.Dates.WeekdayName(d))));
        }
        else if (r.Unit == RepeatUnit.Month && start is { } day)
        {
            text += " " + (r.ByWeekday ? MonthWeekday(day) : Text.T("Repeat.OnDay", day.Day));
        }

        return r.Until is { } until ? text + " " + Text.T("Repeat.Until", Dates.WithYear(until)) : text;
    }

    /// <summary>"on the 2nd Tuesday", "on the last Friday".</summary>
    public static string MonthWeekday(DateOnly day)
    {
        var week = ((day.Day - 1) / 7) + 1;
        return Text.T("Repeat.OnThe." + week, Domain.Texts.Dates.WeekdayName(day.DayOfWeek));
    }
}
