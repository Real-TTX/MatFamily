using System.Globalization;
using System.Text.Json;

namespace MatFamily.Services.Apps;

/// <summary>A value of the body that is not what the field takes (a text for a number, a date that is none): answered as 422 with the field.</summary>
public sealed class ApiBodyException(string field) : Exception($"The value of {field} is not valid.")
{
    public string Field { get; } = field;
}

/// <summary>
/// The JSON object a client sent to the API for apps. A field that is missing is not touched (<see cref="Has"/>), one that is <c>null</c> is cleared; names are read
/// without regard to case and unknown fields are ignored (a newer client may send more). Ids come as strings (<c>"47"</c>) or as numbers.
/// </summary>
public sealed class ApiBody
{
    private readonly Dictionary<string, JsonElement> fields;

    private ApiBody(Dictionary<string, JsonElement> fields) => this.fields = fields;

    public static ApiBody Empty { get; } = new(new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase));

    /// <summary>The body as an object; null when it is something else.</summary>
    public static ApiBody? From(JsonElement json)
    {
        if (json.ValueKind != JsonValueKind.Object)
        {
            return null;
        }

        var fields = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        foreach (var property in json.EnumerateObject())
        {
            fields[property.Name] = property.Value.Clone();
        }

        return new ApiBody(fields);
    }

    /// <summary>The fields of a form: every value is a text, an empty one is null.</summary>
    public static ApiBody From(IFormCollection form)
        => new(form.ToDictionary(f => f.Key, f => f.Value.ToString() is { Length: > 0 } text ? JsonSerializer.SerializeToElement(text) : default, StringComparer.OrdinalIgnoreCase));

    public bool Has(string name) => fields.ContainsKey(name);

    private bool TryGet(string name, out JsonElement value) => fields.TryGetValue(name, out value) && value.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined);

    public string? Text(string name)
    {
        if (!TryGet(name, out var v))
        {
            return null;
        }

        return v.ValueKind switch
        {
            JsonValueKind.String => Fields.Clean(v.GetString()),
            JsonValueKind.Number => v.GetRawText(),
            _ => throw new ApiBodyException(name),
        };
    }

    public long? Id(string name)
    {
        if (!TryGet(name, out var v))
        {
            return null;
        }

        return IdOf(v) ?? throw new ApiBodyException(name);
    }

    public int? Int(string name)
    {
        if (!TryGet(name, out var v))
        {
            return null;
        }

        if (v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out var n))
        {
            return n;
        }

        return v.ValueKind == JsonValueKind.String && int.TryParse(v.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var s) ? s : throw new ApiBodyException(name);
    }

    public bool? Bool(string name)
    {
        if (!TryGet(name, out var v))
        {
            return null;
        }

        return v.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            JsonValueKind.String when bool.TryParse(v.GetString(), out var b) => b,
            _ => throw new ApiBodyException(name),
        };
    }

    /// <summary>A date <c>yyyy-MM-dd</c>.</summary>
    public DateOnly? Date(string name)
        => Text(name) is { } text ? Dates.ParseIso(text) is { } d && text.Length == 10 ? d : throw new ApiBodyException(name) : null;

    /// <summary>A time <c>HH:mm</c>.</summary>
    public TimeOnly? Time(string name)
        => Text(name) is { } text ? Dates.ParseTime(text) ?? throw new ApiBodyException(name) : null;

    public Guid? Guid(string name)
        => Text(name) is { } text ? System.Guid.TryParse(text, out var g) ? g : throw new ApiBodyException(name) : null;

    /// <summary>A list of ids (<c>["4", 7]</c>); null when the field is missing or null.</summary>
    public List<long>? Ids(string name)
    {
        if (!TryGet(name, out var v))
        {
            return null;
        }

        if (v.ValueKind != JsonValueKind.Array)
        {
            throw new ApiBodyException(name);
        }

        return v.EnumerateArray().Select(e => IdOf(e) ?? throw new ApiBodyException(name)).ToList();
    }

    /// <summary>A list of texts; null when the field is missing or null.</summary>
    public List<string>? Texts(string name)
    {
        if (!TryGet(name, out var v))
        {
            return null;
        }

        if (v.ValueKind != JsonValueKind.Array)
        {
            throw new ApiBodyException(name);
        }

        return v.EnumerateArray().Select(e => e.ValueKind == JsonValueKind.String ? Fields.Clean(e.GetString()) ?? string.Empty : throw new ApiBodyException(name)).ToList();
    }

    private static long? IdOf(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.Number when v.TryGetInt64(out var n) && n > 0 => n,
        JsonValueKind.String when long.TryParse(v.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out var s) && s > 0 => s,
        _ => null,
    };
}
