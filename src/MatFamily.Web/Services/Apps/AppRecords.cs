using System.Globalization;
using MatFamily.Data;
using MatFamily.Domain.Shopping;
using MatFamily.Localization;

namespace MatFamily.Services.Apps;

/// <summary>An error of the API for apps: <c>{ "error", "message", "field"? }</c>, the message in the person's language.</summary>
public sealed record ApiFailure(int Status, string Error, string Message, string? Field = null)
{
    public static ApiFailure NotFound() => new(StatusCodes.Status404NotFound, "not_found", Text.T("Problem.Missing"));

    public static ApiFailure Invalid(string field, string message) => new(StatusCodes.Status422UnprocessableEntity, "invalid", message, field);

    public static ApiFailure From(Problem p) => p switch
    {
        { NotFound: true } => NotFound(),
        { Forbidden: true } => new(StatusCodes.Status403Forbidden, "forbidden", p.Message),
        _ => new(StatusCodes.Status422UnprocessableEntity, "invalid", p.Message, p.Field.Length == 0 ? null : char.ToLowerInvariant(p.Field[0]) + p.Field[1..]),
    };
}

// The records of the API for apps (docs/APP-API.md): camelCase, ids as numbers, days yyyy-MM-dd, times HH:mm ("floating": the wall clock of the family), moments in UTC.

public sealed record PersonRecord(long Id, string Name, string Email, string Language, string TimeZone);

public sealed record CircleRecord(long Id, string Name, string Color, string Role, int Members);

public sealed record MemberRecord(long Id, string Name, string Initials, string Color, string Role, string? Birthday, bool HasAccount, bool IsMe);

public sealed record CircleDetail(long Id, string Name, string Color, string Role, long MemberId, IReadOnlyList<MemberRecord> Members);

public sealed record InviteRecord(long Id, string Url, string Role, long? MemberId, DateTime Expires);

public sealed record OccurrenceRecord(long? EventId, string Date, string Title, string Start, string? StartTime, string End, string? EndTime, string? Location, bool Repeats, bool IsPrivate, IReadOnlyList<long> Members, int? Reminder);

/// <summary>A group of a shopping list, in the order of a walk through the shop.</summary>
public sealed record AisleRecord(int Id, string Name);

/// <summary><c>Rule</c> is the small RRULE of docs/APP-API.md; <c>RuleText</c> says it in words.</summary>
public sealed record EventRecord(
    long Id, string Title, string Start, string? StartTime, string End, string? EndTime, string? Location, string? Notes, string? Rule, string? RuleText, bool IsPrivate, int? Reminder,
    IReadOnlyList<long> Members, bool CanDelete);

public sealed record ListRecord(long Id, string Name, string Kind, string Color, int Open, int Done);

public sealed record ItemRecord(
    long Id, long ListId, string Text, string? Quantity, int Aisle, string? AisleName, string? Notes, long? Assignee, string? Due, string? DueTime, string? Rule, string? RuleText, bool Done, DateTime? DoneAt);

/// <param name="Added">After adding: the ids of the entries that are new or were raised.</param>
public sealed record ListDetail(ListRecord List, IReadOnlyList<ItemRecord> Items, IReadOnlyList<long>? Added = null);

public sealed record RecipeRecord(long Id, string Name, int Servings, int? Minutes, bool Favorite, long? Photo);

public sealed record RecipeDetail(long Id, string Name, int Servings, int? Minutes, bool Favorite, long? Photo, string Ingredients, string Steps, string? Source, int For, IReadOnlyList<string> Lines);

public sealed record MealRecord(long Id, string Date, string Kind, string Text, long? RecipeId, string Title);

public sealed record PhotoRecord(long Id, int Width, int Height);

public sealed record CommentRecord(long Id, long Author, string AuthorName, string Text, DateTime Created, bool CanDelete);

public sealed record PostRecord(
    long Id, long Author, string AuthorName, string AuthorColor, string Text, DateTime Created, IReadOnlyList<PhotoRecord> Photos, int Likes, bool Liked, IReadOnlyList<CommentRecord> Comments, bool CanDelete);

public sealed record HomeRecord(
    string Today, IReadOnlyList<OccurrenceRecord> Now, IReadOnlyList<OccurrenceRecord> Soon, IReadOnlyList<ItemRecord> Tasks, IReadOnlyList<ListRecord> Lists, IReadOnlyList<MealRecord> Meals, IReadOnlyList<PostRecord> Posts);

/// <summary>From the entities to the records.</summary>
public static class Records
{
    /// <summary>An enum as the API writes it: its name in lower case.</summary>
    public static string Name<T>(T value)
        where T : struct, Enum
        => value.ToString().ToLowerInvariant();

    /// <summary>Reads what <see cref="Name{T}"/> wrote; never a number.</summary>
    public static T? Parse<T>(string? text)
        where T : struct, Enum
        => text is { Length: > 0 } && char.IsLetter(text[0]) && Enum.TryParse<T>(text, ignoreCase: true, out var value) && Enum.IsDefined(value) ? value : null;

    public static CircleRecord Of(CircleInfo c) => new(c.Id, c.Name, c.Color, Name(c.Role), c.Members);

    public static MemberRecord Of(FamilyContext f, Member m) => new(m.Id, m.Name, Ui.Initials(m.Name), m.Color, Name(m.Role), Day(m.Birthday), m.PersonId is not null, m.Id == f.Me.Id);

    public static CircleDetail Of(FamilyContext f) => new(f.CircleId, f.Circle.Name, f.Circle.Color, Name(f.Me.Role), f.Me.Id, [.. f.Members.Select(m => Of(f, m))]);

    public static OccurrenceRecord Of(Occurrence o)
        => new(o.EventId, Dates.Iso(o.Date), o.Title, Dates.Iso(o.Start), Time(o.StartTime), Dates.Iso(o.End), Time(o.EndTime), o.Location, o.Repeats, o.IsPrivate, [.. o.Members.Select(m => m.Id)], o.Reminder);

    public static EventRecord Of(FamilyContext f, CalendarEvent e)
        => new(e.Id, e.Title, Dates.Iso(e.StartDate), Time(e.StartTime), Dates.Iso(e.EndDate), Time(e.EndTime), e.Location, e.Notes, e.Rule, RepeatText.Of(e.Rule, e.StartDate), e.IsPrivate, e.ReminderMinutes,
            [.. e.Members.Select(m => m.MemberId)], f.CanDelete(e));

    public static ListRecord Of(ListInfo l) => new(l.Id, l.Name, Name(l.Kind), l.Color, l.Open, l.Done);

    public static ItemRecord Of(ListItem i)
        => new(i.Id, i.ListId, i.Text, i.Quantity, i.Aisle, FamilyText.AisleName((Aisle)i.Aisle), i.Notes, i.AssigneeId, Day(i.DueDate), Time(i.DueTime), i.Rule, RepeatText.Of(i.Rule, i.RuleStart ?? i.DueDate), i.IsDone, i.DoneDate);

    public static RecipeRecord Of(Recipe r) => new(r.Id, r.Name, r.Servings, r.Minutes, r.IsFavorite, r.PhotoId);

    public static RecipeDetail Detail(Recipe r) => Detail(r, r.Servings);

    /// <summary><c>Ingredients</c> as they were typed, <c>Lines</c> for that many <paramref name="servings"/>.</summary>
    public static RecipeDetail Detail(Recipe r, int servings)
        => new(r.Id, r.Name, r.Servings, r.Minutes, r.IsFavorite, r.PhotoId, r.Ingredients, r.Steps, r.SourceUrl, servings, [.. KitchenService.Ingredients(r, servings).Select(KitchenService.Line)]);

    public static MealRecord Of(Meal m) => new(m.Id, Dates.Iso(m.Date), Name(m.Kind), m.Text, m.RecipeId, FamilyText.MealTitle(m));

    public static PostRecord Of(FamilyContext f, Post p)
    {
        var author = f.Who(p.AuthorId);
        return new PostRecord(p.Id, p.AuthorId, author?.Name ?? string.Empty, author?.Color ?? Palette.Colors[0], p.Text, p.CreateDate, [.. p.Photos.Select(x => new PhotoRecord(x.Id, x.Width, x.Height))],
            p.Likes.Count, p.Likes.Any(l => l.MemberId == f.Me.Id), [.. p.Comments.Select(c => Of(f, c))], f.CanRemove(p.AuthorId));
    }

    public static CommentRecord Of(FamilyContext f, PostComment c) => new(c.Id, c.AuthorId, f.Who(c.AuthorId)?.Name ?? string.Empty, c.Text, c.CreateDate, f.CanRemove(c.AuthorId));

    public static HomeRecord Of(FamilyContext f, HomeModel h)
        => new(Dates.Iso(h.Today), [.. h.Now.Select(Of)], [.. h.Soon.Select(Of)], [.. h.Tasks.Select(Of)], [.. h.Lists.Select(Of)], [.. h.Meals.Select(Of)], [.. h.Posts.Select(p => Of(f, p))]);

    private static string? Day(DateOnly? day) => day is { } d ? Dates.Iso(d) : null;

    private static string? Time(TimeOnly? time) => time?.ToString("HH:mm", CultureInfo.InvariantCulture);
}
