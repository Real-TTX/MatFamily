using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Html;

namespace MatFamily.Services;

/// <summary>Small helpers for the markup of the toolkit: icons, the logo, names.</summary>
public static partial class Ui
{
    public const string AppId = "matfamily";
    public const string AppName = "MatFamily";

    /// <summary>The accent: rosewood. White text on it reaches 4.98:1.</summary>
    public const string Accent = "#b0506e";

    [GeneratedRegex("^[a-z0-9-]+$")]
    private static partial Regex NameRegex();

    [GeneratedRegex("^#[0-9a-fA-F]{6}$")]
    private static partial Regex ColourRegex();

    /// <summary>An icon from the page's inline sprite (the toolkit's and the app's own).</summary>
    public static IHtmlContent Icon(string name, string? extraClass = null, string? colour = null)
    {
        if (!NameRegex().IsMatch(name))
        {
            throw new ArgumentException($"'{name}' is not an icon name.", nameof(name));
        }

        var cls = string.IsNullOrEmpty(extraClass) ? "mat-icon" : $"mat-icon {extraClass}";
        var data = IsColour(colour) ? $" data-colour=\"{colour}\"" : string.Empty;
        return new HtmlString($"<svg class=\"{cls}\"{data} aria-hidden=\"true\" focusable=\"false\"><use href=\"#mat-i-{name}\"></use></svg>");
    }

    public static bool IsColour(string? value) => value is not null && ColourRegex().IsMatch(value);

    /// <summary>The logo of the menu and the sign-in: the mark of MatFamily (on the accent).</summary>
    public static IHtmlContent Logo(string size = "md")
        => new HtmlString($"<span class=\"mat-logo mat-logo--{size} mf-logo\" role=\"img\" aria-label=\"{AppName}\"><svg class=\"mat-icon\" aria-hidden=\"true\" focusable=\"false\"><use href=\"#mat-i-matfamily\"></use></svg></span>");

    public static string Initials(string name)
    {
        var letters = string.Concat(name.Split(' ', StringSplitOptions.RemoveEmptyEntries).Take(2).Select(p => char.ToUpperInvariant(p[0])));
        return letters.Length == 0 ? "?" : letters;
    }

    /// <summary>The round picture of a member: the first letters on their colour (a class of app.css; the pages have no inline styles).</summary>
    public static IHtmlContent Avatar(Data.Member? member, string? extraClass = null)
        => new HtmlString($"<span class=\"mat-avatar mf-avatar {Palette.Class(member?.Color)}{(extraClass is null ? string.Empty : " " + extraClass)}\" aria-hidden=\"true\">{System.Net.WebUtility.HtmlEncode(Initials(member?.Name ?? "?"))}</span>");

    /// <summary>The words and the class of the colour of a due date.</summary>
    public static (string Text, string Class) Due(DateOnly date, TimeOnly? time, DateOnly today)
        => (Dates.Relative(date, time, today), date < today ? "mf-due--overdue" : date == today ? "mf-due--today" : string.Empty);
}
