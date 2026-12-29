namespace MatFamily.Domain.Tests;

public sealed class RepeatTests
{
    private static DateOnly D(string iso) => DateOnly.ParseExact(iso, "yyyy-MM-dd");

    private static string Days(string rule, string start, string from, string to)
        => string.Join(' ', Repeat.Parse(rule)!.Between(D(start), D(from), D(to)).Select(d => d.ToString("MM-dd")));

    [Theory]
    [InlineData("FREQ=DAILY", "2026-12-29", "2026-12-28", "2027-01-01", "12-29 12-30 12-31 01-01")]
    [InlineData("FREQ=DAILY;INTERVAL=3", "2026-12-01", "2026-12-20", "2026-12-31", "12-22 12-25 12-28 12-31")]
    [InlineData("FREQ=WEEKLY", "2026-12-01", "2026-12-10", "2026-12-31", "12-15 12-22 12-29")]
    [InlineData("FREQ=WEEKLY;BYDAY=MO,TH", "2026-12-03", "2026-12-01", "2026-12-15", "12-03 12-07 12-10 12-14")]
    [InlineData("FREQ=WEEKLY;INTERVAL=2;BYDAY=MO,WE", "2026-12-02", "2026-12-01", "2026-12-31", "12-02 12-14 12-16 12-28 12-30")]
    [InlineData("FREQ=MONTHLY", "2026-01-31", "2026-02-01", "2026-05-31", "02-28 03-31 04-30 05-31")]
    [InlineData("FREQ=MONTHLY;X-BYWEEKDAY=1", "2026-12-08", "2026-12-01", "2027-03-31", "12-08 01-12 02-09 03-09")]
    [InlineData("FREQ=MONTHLY;X-BYWEEKDAY=1", "2026-12-29", "2027-01-01", "2027-03-31", "01-26 02-23 03-30")]
    [InlineData("FREQ=YEARLY", "2024-02-29", "2025-01-01", "2028-12-31", "02-28 02-28 02-28 02-29")]
    [InlineData("FREQ=WEEKLY;UNTIL=20261215", "2026-12-01", "2026-12-01", "2027-01-31", "12-01 12-08 12-15")]
    public void Between_names_the_occurrences(string rule, string start, string from, string to, string expected)
        => Assert.Equal(expected, Days(rule, start, from, to));

    [Fact]
    public void The_start_is_an_occurrence_even_off_the_weekdays()
        => Assert.Equal("12-01 12-04 12-11", Days("FREQ=WEEKLY;BYDAY=FR", "2026-12-01", "2026-12-01", "2026-12-15"));

    /// <summary>The walk starts near the asked days: the shortcut must name the same days as counting from the start.</summary>
    [Theory]
    [InlineData("FREQ=DAILY;INTERVAL=7")]
    [InlineData("FREQ=WEEKLY;INTERVAL=3;BYDAY=SU,MO,SA")]
    [InlineData("FREQ=MONTHLY;INTERVAL=5")]
    [InlineData("FREQ=MONTHLY;INTERVAL=2;X-BYWEEKDAY=1")]
    [InlineData("FREQ=YEARLY;INTERVAL=2")]
    public void A_late_window_names_the_same_days_as_the_whole_series(string rule)
    {
        var repeat = Repeat.Parse(rule)!;
        foreach (var start in new[] { D("2019-08-31"), D("2020-02-29"), D("2021-01-03") })
        {
            var all = repeat.Between(start, start, D("2030-12-31")).ToList();
            Assert.Equal(all.Order(), all);
            Assert.Equal(all.Distinct(), all);
            for (var from = D("2026-01-01"); from < D("2027-06-01"); from = from.AddDays(17))
            {
                var to = from.AddDays(41);
                Assert.Equal(all.Where(d => d >= from && d <= to), repeat.Between(start, from, to));
                Assert.Equal(all.First(d => d > from), repeat.Next(start, from));
            }
        }
    }

    [Fact]
    public void Next_is_null_after_the_end()
    {
        var repeat = Repeat.Parse("FREQ=WEEKLY;UNTIL=20261215")!;
        Assert.Equal(D("2026-12-15"), repeat.Next(D("2026-12-01"), D("2026-12-08")));
        Assert.Null(repeat.Next(D("2026-12-01"), D("2026-12-15")));
        Assert.False(repeat.IsOn(D("2026-12-01"), D("2026-12-22")));
    }

    [Fact]
    public void A_series_at_the_end_of_the_calendar_ends()
        => Assert.Equal(2, Repeat.Parse("FREQ=YEARLY")!.Between(D("9998-06-01"), D("9998-01-01"), DateOnly.MaxValue).Count());

    [Theory]
    [InlineData("FREQ=DAILY")]
    [InlineData("FREQ=WEEKLY;INTERVAL=2;BYDAY=MO,TH;UNTIL=20270131")]
    [InlineData("FREQ=MONTHLY;X-BYWEEKDAY=1")]
    [InlineData("FREQ=YEARLY;UNTIL=20300101")]
    public void A_rule_reads_back(string rule) => Assert.Equal(rule, Repeat.Parse(rule)!.ToRule());

    [Theory]
    [InlineData("")]
    [InlineData("INTERVAL=2")]
    [InlineData("FREQ=HOURLY")]
    [InlineData("FREQ=WEEKLY;INTERVAL=0")]
    [InlineData("FREQ=WEEKLY;INTERVAL=100")]
    [InlineData("FREQ=WEEKLY;BYDAY=XX")]
    [InlineData("FREQ=DAILY;UNTIL=never")]
    [InlineData("FREQ=DAILY;COUNT=5")]
    public void Anything_else_is_no_rule(string rule) => Assert.Null(Repeat.Parse(rule));
}
