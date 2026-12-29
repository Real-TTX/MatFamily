using System.Globalization;
using System.Text.RegularExpressions;

namespace MatFamily.Domain.Shopping;

/// <summary>An entry of a shopping list or a recipe, read from one line: "500 g Mehl" → 500, g, Mehl.</summary>
/// <param name="Value">The number; null when the line has none ("etwas Salz").</param>
/// <param name="Unit">The unit in its short form; empty for a count.</param>
/// <param name="Name">What it is.</param>
public sealed record Amount(decimal? Value, string Unit, string Name)
{
    /// <summary>"500 g", "2", or empty.</summary>
    public string Quantity(CultureInfo culture)
        => Value is not { } v ? string.Empty : Unit.Length == 0 ? Number(v, culture) : Number(v, culture) + " " + Unit;

    private static string Number(decimal value, CultureInfo culture) => decimal.Round(value, 2).ToString("0.##", culture);
}

/// <summary>Reads and scales the amounts of recipes and shopping lists (German and English units, 1/2 and ½, 1,5 and 1.5).</summary>
public static partial class Amounts
{
    private static readonly Dictionary<string, string> Units = new(StringComparer.OrdinalIgnoreCase)
    {
        ["g"] = "g", ["gr"] = "g", ["gramm"] = "g", ["kg"] = "kg", ["kilo"] = "kg", ["mg"] = "mg",
        ["ml"] = "ml", ["cl"] = "cl", ["l"] = "l", ["liter"] = "l", ["litre"] = "l",
        ["el"] = "EL", ["tl"] = "TL", ["tbsp"] = "tbsp", ["tsp"] = "tsp", ["cup"] = "cup", ["cups"] = "cups",
        ["prise"] = "Prise", ["prisen"] = "Prisen", ["bund"] = "Bund", ["dose"] = "Dose", ["dosen"] = "Dosen",
        ["packung"] = "Packung", ["packungen"] = "Packungen", ["pck"] = "Pck.", ["pkg"] = "Pck.", ["päckchen"] = "Päckchen",
        ["becher"] = "Becher", ["glas"] = "Glas", ["gläser"] = "Gläser", ["flasche"] = "Flasche", ["flaschen"] = "Flaschen",
        ["zehe"] = "Zehe", ["zehen"] = "Zehen", ["scheibe"] = "Scheibe", ["scheiben"] = "Scheiben",
        ["stück"] = "Stück", ["stk"] = "Stück", ["kiste"] = "Kiste", ["kisten"] = "Kisten",
        ["can"] = "can", ["cans"] = "cans", ["pack"] = "pack", ["packs"] = "packs", ["bottle"] = "bottle", ["bottles"] = "bottles",
    };

    [GeneratedRegex(@"^\s*(?<n>\d+(?:[.,]\d+)?(?:\s*[½¼¾⅓⅔]|\s+\d+/\d+|/\d+)?|[½¼¾⅓⅔])\s*(?:[x×]\s+)?(?<rest>.*)$", RegexOptions.CultureInvariant)]
    private static partial Regex Leading();

    /// <summary>Reads a line; never fails (a line without a number is a name).</summary>
    public static Amount Read(string? line)
    {
        var text = (line ?? string.Empty).Trim();
        var match = Leading().Match(text);
        if (!match.Success || Number(match.Groups["n"].Value) is not { } value)
        {
            return new Amount(null, string.Empty, text);
        }

        var rest = match.Groups["rest"].Value.Trim();
        var space = rest.IndexOf(' ');
        if (space > 0 && Units.TryGetValue(rest[..space].TrimEnd('.'), out var unit))
        {
            var name = rest[(space + 1)..].Trim();
            return name.Length > 0 ? new Amount(value, unit, name) : new Amount(null, string.Empty, text);
        }

        return rest.Length > 0 ? new Amount(value, string.Empty, rest) : new Amount(null, string.Empty, text);
    }

    /// <summary>The amount for other servings: 4 → 6 servings makes 200 g to 300 g. A line without a number stays.</summary>
    public static Amount Scale(Amount amount, int from, int to)
        => amount.Value is { } v && from > 0 && to > 0 && from != to ? amount with { Value = decimal.Round(v * to / from, 2) } : amount;

    // weights and volumes can be added across their units
    private static readonly Dictionary<string, (string Base, decimal Factor)> Measures = new(StringComparer.Ordinal)
    {
        ["mg"] = ("g", 0.001m), ["g"] = ("g", 1), ["kg"] = ("g", 1000), ["ml"] = ("ml", 1), ["cl"] = ("ml", 10), ["l"] = ("ml", 1000),
    };

    /// <summary>Whether two amounts are one entry of a shopping list: the same thing, in units that can be added (or both without a number).</summary>
    public static bool CanAdd(Amount a, Amount b)
        => a.Name.Equals(b.Name, StringComparison.CurrentCultureIgnoreCase) && a.Value is null == b.Value is null && Measure(a.Unit) == Measure(b.Unit);

    /// <summary>The sum of two amounts <see cref="CanAdd"/> allows: 200 g + 300 g = 500 g, 500 ml + 1 l = 1.5 l.</summary>
    public static Amount Add(Amount a, Amount b)
    {
        if (a.Value is not { } x || b.Value is not { } y)
        {
            return a;
        }

        if (!Measures.TryGetValue(a.Unit, out var of) || !Measures.TryGetValue(b.Unit, out var other))
        {
            return a with { Value = x + y };
        }

        var sum = (x * of.Factor) + (y * other.Factor);
        return sum >= 1000 ? a with { Value = sum / 1000, Unit = of.Base == "g" ? "kg" : "l" } : a with { Value = sum, Unit = of.Base };
    }

    private static string Measure(string unit) => Measures.TryGetValue(unit, out var m) ? m.Base : unit;

    /// <summary>
    /// Adds lines of the same thing ("200 g Mehl" + "300 g Mehl" = "500 g Mehl"), in the order they came. Units that have nothing to do with each other stay apart:
    /// nobody can add a can and 200 g.
    /// </summary>
    public static IReadOnlyList<Amount> Sum(IEnumerable<Amount> lines)
    {
        var order = new List<string>();
        var sums = new Dictionary<string, Amount>(StringComparer.Ordinal);
        foreach (var line in lines.Where(l => l.Name.Length > 0))
        {
            var key = line.Name.ToLowerInvariant() + "\n" + Measure(line.Unit) + "\n" + (line.Value is null ? "-" : "+");
            if (sums.TryGetValue(key, out var known))
            {
                sums[key] = Add(known, line);
            }
            else
            {
                order.Add(key);
                sums[key] = line;
            }
        }

        return [.. order.Select(k => sums[k])];
    }

    private static decimal? Number(string text)
    {
        decimal sum = 0;
        var rest = text.Trim();
        foreach (var (sign, value) in (ReadOnlySpan<(char, decimal)>)[('½', 0.5m), ('¼', 0.25m), ('¾', 0.75m), ('⅓', 1m / 3), ('⅔', 2m / 3)])
        {
            if (rest.EndsWith(sign))
            {
                sum = value;
                rest = rest[..^1].Trim();
                break;
            }
        }

        foreach (var part in rest.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var slash = part.IndexOf('/');
            if (slash > 0)
            {
                if (!Read(part[..slash], out var top) || !Read(part[(slash + 1)..], out var bottom) || bottom == 0)
                {
                    return null;
                }

                sum += top / bottom;
            }
            else if (Read(part, out var whole))
            {
                sum += whole;
            }
            else
            {
                return null;
            }
        }

        return sum is > 0 and < 1_000_000 ? sum : null;

        static bool Read(string s, out decimal value)
            => decimal.TryParse(s.Replace(',', '.'), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out value);
    }
}
