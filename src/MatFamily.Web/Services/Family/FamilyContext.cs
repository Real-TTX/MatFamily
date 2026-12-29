using MatFamily.Data;

namespace MatFamily.Services;

/// <summary>
/// Who does something, and where: the circle and the member the person is in it. Every service of the contents takes it as its first argument and looks at nothing outside
/// <see cref="CircleId"/>; only <see cref="CircleService"/> makes one, so whoever holds it is a member.
/// </summary>
/// <param name="Members">Who is in the circle, in its order.</param>
/// <param name="Former">Who was: what they wrote keeps their name.</param>
public sealed record FamilyContext(Circle Circle, Member Me, IReadOnlyList<Member> Members, IReadOnlyList<Member> Former)
{
    public long CircleId => Circle.Id;

    public long PersonId => Me.PersonId ?? 0;

    public bool IsAdmin => Me.Role == MemberRole.Admin;

    /// <summary>Makes and changes events, lists, recipes and posts (everybody but a guest).</summary>
    public bool CanEdit => Me.Role != MemberRole.Guest;

    /// <summary>Deletes it: a child only what it made itself.</summary>
    public bool CanDelete(Entity entity) => Me.Role is MemberRole.Admin or MemberRole.Adult || (Me.Role == MemberRole.Child && entity.CreateUserId == PersonId);

    /// <summary>Changes a post or a comment: only its author. An administrator may delete it (<see cref="CanRemove"/>).</summary>
    public bool IsAuthor(long memberId) => memberId == Me.Id;

    public bool CanRemove(long authorId) => IsAuthor(authorId) || IsAdmin;

    public Member? Member(long? id) => id is null ? null : Members.FirstOrDefault(m => m.Id == id);

    /// <summary>Who wrote or did it, also when they are not in the circle any more.</summary>
    public Member? Who(long? id) => Member(id) ?? Former.FirstOrDefault(m => m.Id == id);

    /// <summary>The ids that are members of the circle, once each and in the order of the circle.</summary>
    public List<long> OnlyMembers(IEnumerable<long>? ids)
    {
        var wanted = (ids ?? []).ToHashSet();
        return [.. Members.Where(m => wanted.Contains(m.Id)).Select(m => m.Id)];
    }
}
