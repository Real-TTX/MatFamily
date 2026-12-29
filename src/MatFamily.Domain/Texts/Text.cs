using System.Globalization;

namespace MatFamily.Domain.Texts;

/// <summary>
/// The language of the texts of the domain (dates in words): German or English. An app sets <see cref="Current"/> (the desktop
/// app) or a <see cref="Resolver"/> (MatFamily's server: the language of the request); <see cref="In{T}"/> runs a piece of code in another one.
/// </summary>
public static class Languages
{
    private static readonly AsyncLocal<string?> Scoped = new();

    /// <summary>The language of the app (<c>de</c> or <c>en</c>) when no <see cref="Resolver"/> answers.</summary>
    public static string Current { get; set; } = "de";

    /// <summary>The language of the moment (e.g. the UI culture of a request); null = <see cref="Current"/>.</summary>
    public static Func<string?>? Resolver { get; set; }

    public static bool IsGerman => (Scoped.Value ?? Resolver?.Invoke() ?? Current) != "en";

    /// <summary>Runs <paramref name="action"/> in a language (tests).</summary>
    public static T In<T>(string language, Func<T> action)
    {
        var before = Scoped.Value;
        Scoped.Value = language;
        try
        {
            return action();
        }
        finally
        {
            Scoped.Value = before;
        }
    }
}

/// <summary>
/// The texts of the domain, English and German: the same as in MatFamily's catalog (<c>Resources/Texts</c> › Common.Date.*, Common.Duration.*;
/// MatFamily's test <c>DomainTextTests</c> holds them together).
/// </summary>
public static class Text
{
    private static readonly Dictionary<string, (string En, string De)> Catalog = new(StringComparer.Ordinal)
    {
        ["Common.Date.Today"] = ("Today", "Heute"),
        ["Common.Date.Tomorrow"] = ("Tomorrow", "Morgen"),
        ["Common.Date.DayAfterTomorrow"] = ("Day after tomorrow", "Übermorgen"),
        ["Common.Date.Yesterday"] = ("Yesterday", "Gestern"),
        ["Common.Duration.Minutes"] = ("{0} min", "{0} Min."),
        ["Common.Duration.Hours"] = ("{0} h", "{0} Std."),
        ["Common.Duration.HoursMinutes"] = ("{0} h {1} min", "{0} Std. {1} Min."),
    };

    /// <summary>Every key of the domain's texts (for the test that compares them with MatFamily's catalog).</summary>
    public static IEnumerable<(string Key, string En, string De)> All => Catalog.Select(pair => (pair.Key, pair.Value.En, pair.Value.De));

    /// <summary>The text of a key in the current language, with its placeholders filled; the key itself when it is unknown.</summary>
    public static string T(string key, params object[] args)
    {
        if (!Catalog.TryGetValue(key, out var text))
        {
            return key;
        }

        var format = Languages.IsGerman ? text.De : text.En;
        return args.Length == 0 ? format : string.Format(CultureInfo.InvariantCulture, format, args);
    }
}
