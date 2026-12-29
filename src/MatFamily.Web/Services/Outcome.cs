using MatFamily.Localization;

namespace MatFamily.Services;

/// <summary>Why something was not done: the field it is about (empty = the whole form) and a message in the language of the request.</summary>
public sealed record Problem(string Field, string Message, bool NotFound = false, bool Forbidden = false);

/// <summary>The answer of the business layer to a change: the value, or the problem. Pages show it at the field, the API for apps answers 404, 403 or 422.</summary>
public sealed record Outcome<T>(T? Value, Problem? Problem)
{
    public bool Ok => Problem is null;

    public static implicit operator Outcome<T>(T value) => new(value, null);

    public static implicit operator Outcome<T>(Problem problem) => new(default, problem);
}

public static class Problems
{
    /// <summary>It is not there, or not for this person: the same answer.</summary>
    public static Problem Missing => new(string.Empty, Text.T("Problem.Missing"), NotFound: true);

    public static Problem Denied => new(string.Empty, Text.T("Problem.Denied"), Forbidden: true);

    public static Problem At(string field, string key, params object[] args) => new(field, Text.T(key, args));
}
