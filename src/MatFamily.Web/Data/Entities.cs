namespace MatFamily.Data;

/// <summary>What every record has: an Id (BIGINT) and who created and changed it, and when (the columns are filled by <see cref="MatFamilyDb"/>).</summary>
public abstract class Entity
{
    public long Id { get; set; }

    public DateTime CreateDate { get; set; }

    public long? CreateUserId { get; set; }

    public DateTime UpdateDate { get; set; }

    public long? UpdateUserId { get; set; }
}

/// <summary>A record that supports soft delete: 0 = deleted, 1 = created, 2 = updated. A deleted record is hidden by a query filter.</summary>
public abstract class SoftEntity : Entity
{
    public const short Deleted = 0;
    public const short Created = 1;
    public const short Updated = 2;

    public short UpdateState { get; set; } = Created;
}

/// <summary>A record of a circle: everything a family has belongs to exactly one, and only its members reach it.</summary>
public abstract class CircleEntity : SoftEntity
{
    public long CircleId { get; set; }
}

/// <summary>What a member may do. Admin: also the circle and its members; Adult and Child: the contents (a child deletes only its own); Guest: read, comment and like.</summary>
public enum MemberRole
{
    Admin = 1,
    Adult = 2,
    Child = 3,
    Guest = 4,
}

/// <summary>A private group: the family, the grandparents, the neighbours. Nothing leaves it.</summary>
public sealed class Circle : SoftEntity
{
    public string Name { get; set; } = string.Empty;

    public string Color { get; set; } = "#b0506e";

    public List<Member> Members { get; set; } = [];
}

/// <summary>
/// Somebody of a circle, with or without an account: events and tasks point to the member, so a child or a dog takes part without signing in, and an account that comes
/// later (<see cref="Invite.MemberId"/>) finds everything in place.
/// </summary>
public sealed class Member : CircleEntity
{
    public Circle? Circle { get; set; }

    /// <summary>The person who signs in as this member; null = without an account.</summary>
    public long? PersonId { get; set; }

    public string Name { get; set; } = string.Empty;

    /// <summary>The colour in the calendar and on the avatar (one of <see cref="Services.Palette"/>).</summary>
    public string Color { get; set; } = "#b0506e";

    public MemberRole Role { get; set; } = MemberRole.Adult;

    public DateOnly? Birthday { get; set; }

    public int SortOrder { get; set; }

    /// <summary>The key of this member's calendar address (iCal), made when it is asked for; a new one ends the old address.</summary>
    public Guid? FeedToken { get; set; }
}

/// <summary>A link that lets one person into a circle, once and until it expires.</summary>
public sealed class Invite : CircleEntity
{
    public Circle? Circle { get; set; }

    public Guid Token { get; set; } = Guid.NewGuid();

    public MemberRole Role { get; set; } = MemberRole.Adult;

    /// <summary>The member without an account the person becomes; null = a new member.</summary>
    public long? MemberId { get; set; }

    public DateTime ExpiresDate { get; set; }

    public DateTime? UsedDate { get; set; }
}

/// <summary>
/// An event, or a series of them (<see cref="Rule"/>). Dates and times are "floating": what stands on the wall clock of the family. An all-day event has no times;
/// <see cref="EndDate"/> is its last day (included).
/// </summary>
public sealed class CalendarEvent : CircleEntity
{
    public string Title { get; set; } = string.Empty;

    public DateOnly StartDate { get; set; }

    public TimeOnly? StartTime { get; set; }

    public DateOnly EndDate { get; set; }

    public TimeOnly? EndTime { get; set; }

    public string? Location { get; set; }

    public string? Notes { get; set; }

    /// <summary>The repetition (<see cref="Domain.Calendar.Repeat"/>); null = once.</summary>
    public string? Rule { get; set; }

    /// <summary>Only those who take part and its creator see it (a surprise party).</summary>
    public bool IsPrivate { get; set; }

    /// <summary>Minutes before the start to remind the people who take part; null = never. An all-day event counts from 09:00 of its day.</summary>
    public int? ReminderMinutes { get; set; }

    public List<EventMember> Members { get; set; } = [];

    public List<EventChange> Changes { get; set; } = [];
}

/// <summary>Who takes part in an event; an event without any is for everybody.</summary>
public sealed class EventMember
{
    public long EventId { get; set; }

    public long MemberId { get; set; }
}

/// <summary>
/// One day of a series that is different: left out, because it was cancelled or because it became an event of its own (<see cref="MovedToId"/>).
/// </summary>
public sealed class EventChange : Entity
{
    public long EventId { get; set; }

    /// <summary>The day the rule names.</summary>
    public DateOnly Date { get; set; }

    public long? MovedToId { get; set; }
}

public enum ListKind
{
    Shopping = 1,
    Tasks = 2,
    Other = 3,
}

/// <summary>A shared list: shopping (grouped by aisle), tasks (with a person and a date), or anything else (packing, wishes).</summary>
public sealed class FamilyList : CircleEntity
{
    public string Name { get; set; } = string.Empty;

    public ListKind Kind { get; set; } = ListKind.Shopping;

    public string Color { get; set; } = "#b0506e";

    public int SortOrder { get; set; }

    public List<ListItem> Items { get; set; } = [];
}

public sealed class ListItem : CircleEntity
{
    public long ListId { get; set; }

    public FamilyList? List { get; set; }

    public string Text { get; set; } = string.Empty;

    /// <summary>"2 l", "500 g" (shopping).</summary>
    public string? Quantity { get; set; }

    /// <summary>The group in the shop (<see cref="Domain.Shopping.Aisle"/>).</summary>
    public int Aisle { get; set; }

    public string? Notes { get; set; }

    public long? AssigneeId { get; set; }

    public DateOnly? DueDate { get; set; }

    public TimeOnly? DueTime { get; set; }

    /// <summary>The repetition of a task: checking it off moves it to its next date.</summary>
    public string? Rule { get; set; }

    /// <summary>The first date of the repetition (the rule counts from it); null without one.</summary>
    public DateOnly? RuleStart { get; set; }

    public bool IsDone { get; set; }

    public DateTime? DoneDate { get; set; }

    public long? DoneById { get; set; }

    public int SortOrder { get; set; }

    /// <summary>The moment (UTC) the last reminder was for: one reminder per date.</summary>
    public DateTime? RemindedFor { get; set; }
}

public sealed class Recipe : CircleEntity
{
    public string Name { get; set; } = string.Empty;

    /// <summary>One ingredient per line, "500 g Mehl".</summary>
    public string Ingredients { get; set; } = string.Empty;

    public string Steps { get; set; } = string.Empty;

    public int Servings { get; set; } = 4;

    public int? Minutes { get; set; }

    public string? SourceUrl { get; set; }

    public bool IsFavorite { get; set; }

    public long? PhotoId { get; set; }
}

public enum MealKind
{
    Breakfast = 1,
    Lunch = 2,
    Dinner = 3,
    Snack = 4,
}

/// <summary>What there is to eat: a recipe, or just words ("Pizza bestellen").</summary>
public sealed class Meal : CircleEntity
{
    public DateOnly Date { get; set; }

    public MealKind Kind { get; set; } = MealKind.Dinner;

    public string Text { get; set; } = string.Empty;

    public long? RecipeId { get; set; }

    public Recipe? Recipe { get; set; }
}

/// <summary>A message on the pin board of the circle, with photos, comments and likes.</summary>
public sealed class Post : CircleEntity
{
    public const int MaxLength = 5000;

    public long AuthorId { get; set; }

    public string Text { get; set; } = string.Empty;

    public List<Photo> Photos { get; set; } = [];

    public List<PostComment> Comments { get; set; } = [];

    public List<PostLike> Likes { get; set; } = [];
}

public sealed class PostComment : CircleEntity
{
    public long PostId { get; set; }

    public long AuthorId { get; set; }

    public string Text { get; set; } = string.Empty;
}

public sealed class PostLike
{
    public long PostId { get; set; }

    public long MemberId { get; set; }
}

/// <summary>A photo of the pin board or of a recipe; its bytes are in <see cref="PhotoContent"/>, so a list never reads them.</summary>
public sealed class Photo : CircleEntity
{
    public long? PostId { get; set; }

    public string ContentType { get; set; } = "image/jpeg";

    public long Size { get; set; }

    public int Width { get; set; }

    public int Height { get; set; }

    public PhotoContent? Content { get; set; }
}

/// <summary>The bytes of a photo (Id = the photo's), in the database: one backup holds everything.</summary>
public sealed class PhotoContent
{
    public long Id { get; set; }

    public byte[] Bytes { get; set; } = [];
}

/// <summary>A reminder that was sent for an occurrence of an event (one per person and moment).</summary>
public sealed class SentReminder
{
    public long EventId { get; set; }

    public long PersonId { get; set; }

    /// <summary>The start of the occurrence (floating) it was for.</summary>
    public DateOnly Date { get; set; }

    public DateTime SentDate { get; set; }
}

/// <summary>A browser or an installed app that receives notifications (Web Push): the subscription the browser handed out. Deleted when the push service says it is gone.</summary>
public sealed class PushDevice : Entity
{
    public long UserId { get; set; }

    /// <summary>The address of the push service for this browser; unique.</summary>
    public string Endpoint { get; set; } = string.Empty;

    /// <summary>The public key (P-256) and the secret of the browser, both base64url: the message is encrypted for them.</summary>
    public string P256dh { get; set; } = string.Empty;

    public string Auth { get; set; } = string.Empty;

    /// <summary>What the device is, for the list in the settings ("iPhone · Safari").</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>The language of the browser when it subscribed (for a person whose language is "automatic").</summary>
    public string Language { get; set; } = string.Empty;

    public DateTime? LastSentDate { get; set; }
}

/// <summary>
/// A person of MatFamily: an account of the host with the same id (<see cref="Hosting.FamilyPerson"/>), and what MatFamily keeps about it. What it is in a circle (name, colour,
/// role) is its <see cref="Member"/>.
/// </summary>
public sealed class Person : Entity
{
    public string DisplayName { get; set; } = string.Empty;

    /// <summary>The address of the account, lower case (a copy of the host's).</summary>
    public string Email { get; set; } = string.Empty;

    /// <summary>The IANA zone "today" and the reminders are computed in.</summary>
    public string TimeZone { get; set; } = "Europe/Berlin";

    /// <summary>en or de; empty = the language of the browser.</summary>
    public string Language { get; set; } = string.Empty;

    /// <summary>The circle the person looks at (the switcher keeps it on every device).</summary>
    public long? CurrentCircleId { get; set; }

    /// <summary>When the overview of the day comes, in the person's zone; null = never.</summary>
    public TimeOnly? DigestTime { get; set; } = new(7, 0);

    public DateOnly? LastDigestDate { get; set; }

    /// <summary>Reminders of events and tasks.</summary>
    public bool NotifyReminders { get; set; } = true;

    /// <summary>New posts, and comments on one's own.</summary>
    public bool NotifyBoard { get; set; } = true;
}

/// <summary>The settings of the installation MatFamily needs itself (one row, Id 1).</summary>
public sealed class FamilySetting : Entity
{
    /// <summary>The key pair of the notifications (VAPID), made at the first need.</summary>
    public string? VapidPublicKey { get; set; }

    public string? VapidPrivateKey { get; set; }
}
