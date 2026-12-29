namespace MatFamily.Services;

/// <summary>The colours of members, lists and circles: white text is readable on each (4.5:1), and no two are easily mixed up in the calendar.</summary>
public static class Palette
{
    public static IReadOnlyList<string> Colors { get; } =
        ["#b0506e", "#1d6fb8", "#2e7d4f", "#b45309", "#7a4fc0", "#0f7a80", "#c2362b", "#5b6b1f", "#a13d9c", "#5a6472"];

    /// <summary>The colour as it is stored; one that is not of the palette becomes the first.</summary>
    public static string Normalize(string? color) => Colors.FirstOrDefault(c => c.Equals(color, StringComparison.OrdinalIgnoreCase)) ?? Colors[0];

    /// <summary>The colour nobody has yet, else the one used least.</summary>
    public static string Next(IEnumerable<string> used)
    {
        var counts = used.GroupBy(c => c).ToDictionary(g => g.Key, g => g.Count());
        return Colors.MinBy(c => counts.GetValueOrDefault(c))!;
    }

    /// <summary>The number of a colour for a CSS class (<c>fam-c3</c>): the pages have no inline styles.</summary>
    public static string Class(string? color) => "fam-c" + (Colors.ToList().IndexOf(Normalize(color)) + 1).ToString(System.Globalization.CultureInfo.InvariantCulture);
}
