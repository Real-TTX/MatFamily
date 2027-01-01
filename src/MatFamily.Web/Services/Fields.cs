namespace MatFamily.Services;

/// <summary>What every text that comes in goes through.</summary>
public static class Fields
{
    /// <summary>The text without the character NUL: nobody types it, and PostgreSQL takes no text with it.</summary>
    public static string? Clean(string? text) => text?.Replace("\0", string.Empty, StringComparison.Ordinal);
}
