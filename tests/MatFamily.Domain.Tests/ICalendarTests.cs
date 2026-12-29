using MatFamily.Domain.Calendar;

namespace MatFamily.Domain.Tests;

public sealed class ICalendarTests
{
    private static readonly DateTime Changed = new(2027, 1, 2, 3, 4, 5, DateTimeKind.Utc);

    private static FeedEvent Event(DateOnly start, TimeOnly? time = null, DateOnly? end = null, TimeOnly? endTime = null, string title = "Sport", Repeat? repeat = null, params DateOnly[] leftOut)
        => new("event-1@matfamily", title, start, time, end ?? start, endTime, null, null, repeat, leftOut, Changed);

    private static string[] Lines(params FeedEvent[] events) => ICalendar.Write("Home", events).Split("\r\n");

    [Fact]
    public void A_whole_day_ends_on_the_next_and_a_time_floats()
    {
        var whole = Lines(Event(new(2027, 3, 1), end: new(2027, 3, 3)));
        Assert.Contains("DTSTART;VALUE=DATE:20270301", whole);
        Assert.Contains("DTEND;VALUE=DATE:20270304", whole);

        var timed = Lines(Event(new(2027, 3, 1), new(17, 30), endTime: new(18, 0)));
        Assert.Contains("DTSTART:20270301T173000", timed);
        Assert.Contains("DTEND:20270301T180000", timed);
        Assert.Contains("DTSTAMP:20270102T030405Z", timed);
    }

    [Fact]
    public void Special_characters_are_escaped_and_no_text_adds_a_line_of_its_own()
    {
        var lines = Lines(Event(new(2027, 3, 1), title: "Cake, tea; and\\or\r\nATTENDEE:mailto:x@example.com"));
        Assert.Contains(lines, l => l.StartsWith(@"SUMMARY:Cake\, tea\; and\\or\n", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.StartsWith("ATTENDEE", StringComparison.Ordinal));
    }

    [Fact]
    public void Long_lines_are_folded_at_75_bytes_and_come_back_whole()
    {
        var title = string.Concat(Enumerable.Repeat("Äpfel 🍎 ", 20)).Trim();
        var text = ICalendar.Write("Home", [Event(new(2027, 3, 1), title: title)]);
        Assert.All(text.Split("\r\n"), l => Assert.True(System.Text.Encoding.UTF8.GetByteCount(l) <= 75, l));
        Assert.Contains("SUMMARY:" + title, text.Replace("\r\n ", string.Empty));
    }

    [Theory]
    [InlineData("2027-03-01", RepeatUnit.Week, 2, false, "FREQ=WEEKLY;INTERVAL=2;WKST=MO")]
    [InlineData("2027-03-09", RepeatUnit.Month, 1, true, "FREQ=MONTHLY;BYDAY=2TU")]
    [InlineData("2027-03-31", RepeatUnit.Month, 1, false, "FREQ=MONTHLY;BYMONTHDAY=28,29,30,31;BYSETPOS=-1")]
    [InlineData("2027-03-30", RepeatUnit.Month, 1, true, "FREQ=MONTHLY;BYDAY=-1TU")]
    [InlineData("2028-02-29", RepeatUnit.Year, 1, false, "FREQ=YEARLY;BYMONTH=2;BYMONTHDAY=28,29;BYSETPOS=-1")]
    public void A_rule_names_the_same_days_as_the_app(string start, RepeatUnit unit, int every, bool byWeekday, string expected)
        => Assert.Equal(expected, ICalendar.Rule(new Repeat(unit, every, ByWeekday: byWeekday), DateOnly.Parse(start, System.Globalization.CultureInfo.InvariantCulture), timed: false));

    [Fact]
    public void Days_left_out_have_the_form_of_the_start()
    {
        var weekly = new Repeat(RepeatUnit.Week, 1);
        Assert.Contains(Lines(Event(new(2027, 3, 1), repeat: weekly, leftOut: new DateOnly(2027, 3, 8))), l => l == "EXDATE;VALUE=DATE:20270308");
        Assert.Contains(Lines(Event(new(2027, 3, 1), new(17, 0), repeat: weekly, leftOut: new DateOnly(2027, 3, 8))), l => l == "EXDATE:20270308T170000");
    }
}
