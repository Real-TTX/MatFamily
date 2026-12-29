using MatFamily.Data;
using MatFamily.Localization;
using Microsoft.EntityFrameworkCore;

namespace MatFamily.Services;

/// <summary>A circle in the switcher and in the API.</summary>
public sealed record CircleInfo(long Id, string Name, string Color, MemberRole Role, int Members);

/// <summary>What the person who opens an invitation sees before saying yes.</summary>
public sealed record InviteInfo(string CircleName, string? InvitedBy, string? MemberName, bool AlreadyMember, long CircleId);

/// <summary>What a form or an app says about a member.</summary>
public sealed record MemberInput(string? Name, string? Color, MemberRole Role, DateOnly? Birthday);

/// <summary>
/// The circles, their members and invitations. A circle always keeps an administrator with an account; who is not a member gets no context
/// (<see cref="ContextAsync(long?, CancellationToken)"/>) and so reaches nothing in it.
/// </summary>
public sealed class CircleService(MatFamilyDb db, CurrentPerson me)
{
    public const int MaxCircles = 20;
    public const int MaxMembers = 60;

    /// <summary>How long an invitation works.</summary>
    public static readonly TimeSpan InviteLife = TimeSpan.FromDays(7);

    private FamilyContext? current;

    public Task<List<CircleInfo>> ListAsync(CancellationToken ct = default)
        => db.Members.AsNoTracking().Where(m => m.PersonId == me.RequiredId && m.Circle!.UpdateState != SoftEntity.Deleted)
            .OrderBy(m => m.Circle!.CreateDate)
            .Select(m => new CircleInfo(m.CircleId, m.Circle!.Name, m.Circle.Color, m.Role, m.Circle.Members.Count))
            .ToListAsync(ct);

    /// <summary>
    /// The context of a circle; null when the person is not in it. Without an id: the circle the person looks at, else the first; null when the person has none.
    /// </summary>
    public async Task<FamilyContext?> ContextAsync(long? circleId = null, CancellationToken ct = default)
    {
        if (current is not null && (circleId is null || current.CircleId == circleId))
        {
            return current;
        }

        var mine = db.Members.Where(m => m.PersonId == me.RequiredId && m.Circle!.UpdateState != SoftEntity.Deleted);
        long id;
        if (circleId is { } asked)
        {
            id = asked;
        }
        else
        {
            var chosen = await db.People.Where(p => p.Id == me.RequiredId).Select(p => p.CurrentCircleId).FirstOrDefaultAsync(ct);
            id = await mine.OrderByDescending(m => m.CircleId == chosen).ThenBy(m => m.Circle!.CreateDate).Select(m => m.CircleId).FirstOrDefaultAsync(ct);
        }

        var circle = await db.Circles.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (circle is null)
        {
            return null;
        }

        var all = await db.Members.IgnoreQueryFilters().Where(m => m.CircleId == id).OrderBy(m => m.SortOrder).ThenBy(m => m.Id).ToListAsync(ct);
        var members = all.Where(m => m.UpdateState != SoftEntity.Deleted).ToList();
        if (members.FirstOrDefault(m => m.PersonId == me.RequiredId) is not { } member)
        {
            return null;
        }

        return current = new FamilyContext(circle, member, members, [.. all.Except(members)]);
    }

    /// <summary>Makes a circle; who makes it is its administrator, and looks at it from now on.</summary>
    public async Task<Outcome<Circle>> CreateAsync(string? name, string? color, CancellationToken ct = default)
    {
        var text = (name ?? string.Empty).Trim();
        if (Check("Name", text, 80) is { } problem)
        {
            return problem;
        }

        if (await db.Members.CountAsync(m => m.PersonId == me.RequiredId, ct) >= MaxCircles)
        {
            return Problems.At("Name", "Circles.TooMany", MaxCircles);
        }

        var circle = new Circle { Name = text, Color = Palette.Normalize(color) };
        circle.Members.Add(new Member { PersonId = me.RequiredId, Name = Short(me.DisplayName), Color = Palette.Colors[0], Role = MemberRole.Admin, SortOrder = 1 });
        db.Circles.Add(circle);
        await db.SaveChangesAsync(ct);

        // the two lists every family starts with, so the first entry needs no set-up
        db.Lists.Add(new FamilyList { CircleId = circle.Id, Name = Text.T("Lists.Shopping"), Kind = ListKind.Shopping, Color = Palette.Colors[2], SortOrder = 1 });
        db.Lists.Add(new FamilyList { CircleId = circle.Id, Name = Text.T("ListKind.Tasks"), Kind = ListKind.Tasks, Color = Palette.Colors[1], SortOrder = 2 });
        await db.SaveChangesAsync(ct);
        await SwitchToAsync(circle.Id, ct);
        return circle;
    }

    public async Task<Outcome<Circle>> UpdateAsync(FamilyContext family, string? name, string? color, CancellationToken ct = default)
    {
        if (!family.IsAdmin)
        {
            return Problems.Denied;
        }

        var text = (name ?? string.Empty).Trim();
        if (Check("Name", text, 80) is { } problem)
        {
            return problem;
        }

        family.Circle.Name = text;
        family.Circle.Color = Palette.Normalize(color);
        await db.SaveChangesAsync(ct);
        return family.Circle;
    }

    /// <summary>Deletes the circle for everybody (the housekeeping removes its contents after 30 days).</summary>
    public async Task<Problem?> DeleteAsync(FamilyContext family, CancellationToken ct = default)
    {
        if (!family.IsAdmin)
        {
            return Problems.Denied;
        }

        db.Circles.Remove(family.Circle);
        await db.SaveChangesAsync(ct);
        current = null;
        return null;
    }

    /// <summary>The person looks at another circle (kept, so every device opens it).</summary>
    public async Task<bool> SwitchAsync(long circleId, CancellationToken ct = default)
    {
        if (!await db.Members.AnyAsync(m => m.CircleId == circleId && m.PersonId == me.RequiredId, ct))
        {
            return false;
        }

        await SwitchToAsync(circleId, ct);
        return true;
    }

    private async Task SwitchToAsync(long circleId, CancellationToken ct)
    {
        await db.People.Where(p => p.Id == me.RequiredId).ExecuteUpdateAsync(s => s.SetProperty(p => p.CurrentCircleId, circleId), ct);
        current = null;
    }

    // ---- members ----------------------------------------------------------------------------------------------------------------------------

    /// <summary>Adds somebody without an account (a small child, a dog); an invitation may give the member an account later.</summary>
    public async Task<Outcome<Member>> AddMemberAsync(FamilyContext family, MemberInput input, CancellationToken ct = default)
    {
        if (!family.IsAdmin)
        {
            return Problems.Denied;
        }

        if (CheckMember(input) is { } problem)
        {
            return problem;
        }

        if (family.Members.Count >= MaxMembers)
        {
            return Problems.At("Name", "Members.TooMany", MaxMembers);
        }

        var member = new Member
        {
            CircleId = family.CircleId,
            Name = input.Name!.Trim(),
            Color = input.Color is null ? Palette.Next(family.Members.Select(m => m.Color)) : Palette.Normalize(input.Color),
            Role = input.Role == MemberRole.Admin ? MemberRole.Adult : input.Role, // only an account can administer
            Birthday = input.Birthday,
            SortOrder = family.Members.Max(m => m.SortOrder) + 1,
        };
        db.Members.Add(member);
        await db.SaveChangesAsync(ct);
        current = null;
        return member;
    }

    /// <summary>Changes a member: an administrator everybody and everything, the others their own name, colour and birthday.</summary>
    public async Task<Outcome<Member>> UpdateMemberAsync(FamilyContext family, long memberId, MemberInput input, CancellationToken ct = default)
    {
        if (family.Member(memberId) is not { } member)
        {
            return Problems.Missing;
        }

        if (!family.IsAdmin && member.Id != family.Me.Id)
        {
            return Problems.Denied;
        }

        if (CheckMember(input) is { } problem)
        {
            return problem;
        }

        if (family.IsAdmin && input.Role != member.Role)
        {
            if (input.Role == MemberRole.Admin && member.PersonId is null)
            {
                return Problems.At("Role", "Members.AdminNeedsAccount");
            }

            if (member.Role == MemberRole.Admin && IsLastAdmin(family, member))
            {
                return Problems.At("Role", "Members.LastAdmin");
            }

            member.Role = input.Role;
        }

        member.Name = input.Name!.Trim();
        member.Color = Palette.Normalize(input.Color ?? member.Color);
        member.Birthday = input.Birthday;
        await db.SaveChangesAsync(ct);
        return member;
    }

    /// <summary>
    /// Takes a member out of the circle: an administrator anybody, everybody themselves. What the member made stays. The last administrator cannot go while others with an
    /// account are there; the last account deletes the circle instead.
    /// </summary>
    public async Task<Problem?> RemoveMemberAsync(FamilyContext family, long memberId, CancellationToken ct = default)
    {
        if (family.Member(memberId) is not { } member)
        {
            return Problems.Missing;
        }

        if (!family.IsAdmin && member.Id != family.Me.Id)
        {
            return Problems.Denied;
        }

        if (IsLastAdmin(family, member))
        {
            return Problems.At(string.Empty, "Members.LastAdmin");
        }

        await db.EventMembers.IgnoreQueryFilters().Where(e => e.MemberId == memberId).ExecuteDeleteAsync(ct);
        await db.Items.Where(i => i.AssigneeId == memberId).ExecuteUpdateAsync(s => s.SetProperty(i => i.AssigneeId, (long?)null).SetProperty(i => i.UpdateDate, DateTime.UtcNow), ct);
        await db.Invites.Where(i => i.MemberId == memberId).ExecuteDeleteAsync(ct);
        member.FeedToken = null;
        db.Members.Remove(member);
        await db.SaveChangesAsync(ct);
        current = null;
        return null;
    }

    private static bool IsLastAdmin(FamilyContext family, Member member)
        => member.Role == MemberRole.Admin && !family.Members.Any(m => m.Id != member.Id && m is { Role: MemberRole.Admin, PersonId: not null });

    // ---- the calendar address ------------------------------------------------------------------------------------------------------------------

    /// <summary>The key of the person's own calendar address; <paramref name="renew"/> makes a new one, and the old address ends.</summary>
    public async Task<Guid> FeedTokenAsync(FamilyContext family, bool renew = false, CancellationToken ct = default)
    {
        if (family.Me.FeedToken is null || renew)
        {
            family.Me.FeedToken = Guid.NewGuid();
            await db.SaveChangesAsync(ct);
        }

        return family.Me.FeedToken.Value;
    }

    public async Task EndFeedAsync(FamilyContext family, CancellationToken ct = default)
    {
        family.Me.FeedToken = null;
        await db.SaveChangesAsync(ct);
    }

    // ---- invitations ----------------------------------------------------------------------------------------------------------------------------

    public Task<List<Invite>> InvitesAsync(FamilyContext family, CancellationToken ct = default)
        => family.IsAdmin
            ? db.Invites.AsNoTracking().Where(i => i.CircleId == family.CircleId && i.UsedDate == null && i.ExpiresDate > DateTime.UtcNow).OrderByDescending(i => i.CreateDate).ToListAsync(ct)
            : Task.FromResult(new List<Invite>());

    /// <summary>Makes an invitation for one person: for a member that has no account yet, or for somebody new with this role.</summary>
    public async Task<Outcome<Invite>> InviteAsync(FamilyContext family, MemberRole role, long? memberId, CancellationToken ct = default)
    {
        if (!family.IsAdmin)
        {
            return Problems.Denied;
        }

        if (memberId is not null)
        {
            if (family.Member(memberId) is not { } member)
            {
                return Problems.Missing;
            }

            if (member.PersonId is not null)
            {
                return Problems.At(string.Empty, "Invites.HasAccount");
            }

            role = member.Role;
        }

        var invite = new Invite { CircleId = family.CircleId, Role = Enum.IsDefined(role) ? role : MemberRole.Adult, MemberId = memberId, ExpiresDate = DateTime.UtcNow + InviteLife };
        db.Invites.Add(invite);
        await db.SaveChangesAsync(ct);
        return invite;
    }

    public async Task<Problem?> RevokeAsync(FamilyContext family, long inviteId, CancellationToken ct = default)
    {
        if (!family.IsAdmin)
        {
            return Problems.Denied;
        }

        var gone = await db.Invites.Where(i => i.Id == inviteId && i.CircleId == family.CircleId).ExecuteDeleteAsync(ct);
        return gone == 0 ? Problems.Missing : null;
    }

    private Task<Invite?> OpenInviteAsync(Guid token, CancellationToken ct)
        => db.Invites.Include(i => i.Circle).FirstOrDefaultAsync(i => i.Token == token && i.UsedDate == null && i.ExpiresDate > DateTime.UtcNow && i.Circle!.UpdateState != SoftEntity.Deleted, ct);

    /// <summary>What an invitation is for, also for somebody without an account yet; null when it does not work (any more).</summary>
    public async Task<InviteInfo?> LookAsync(Guid token, CancellationToken ct = default)
    {
        if (await OpenInviteAsync(token, ct) is not { } invite)
        {
            return null;
        }

        var people = await db.Members.AsNoTracking().Where(m => m.CircleId == invite.CircleId).ToListAsync(ct);
        return new InviteInfo(
            invite.Circle!.Name,
            people.FirstOrDefault(m => m.PersonId == invite.CreateUserId)?.Name,
            people.FirstOrDefault(m => m.Id == invite.MemberId)?.Name,
            me.Id is { } person && people.Any(m => m.PersonId == person),
            invite.CircleId);
    }

    /// <summary>The signed-in person takes the invitation: they become the member it is for, or a new one. An invitation works once.</summary>
    public async Task<Outcome<long>> JoinAsync(Guid token, CancellationToken ct = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        if (await OpenInviteAsync(token, ct) is not { } invite)
        {
            return Problems.At(string.Empty, "Invites.Ended");
        }

        var members = await db.Members.Where(m => m.CircleId == invite.CircleId).ToListAsync(ct);
        if (members.Any(m => m.PersonId == me.RequiredId))
        {
            await SwitchToAsync(invite.CircleId, ct);
            await transaction.CommitAsync(ct);
            return invite.CircleId;
        }

        // two people with the same link: only one of them takes it
        var used = await db.Invites.Where(i => i.Id == invite.Id && i.UsedDate == null).ExecuteUpdateAsync(s => s.SetProperty(i => i.UsedDate, DateTime.UtcNow), ct);
        if (used == 0)
        {
            return Problems.At(string.Empty, "Invites.Ended");
        }

        if (invite.MemberId is { } id && members.FirstOrDefault(m => m.Id == id) is { PersonId: null } waiting)
        {
            waiting.PersonId = me.RequiredId;
        }
        else if (members.Count >= MaxMembers)
        {
            return Problems.At(string.Empty, "Members.TooMany", MaxMembers);
        }
        else
        {
            db.Members.Add(new Member
            {
                CircleId = invite.CircleId,
                PersonId = me.RequiredId,
                Name = Short(me.DisplayName),
                Color = Palette.Next(members.Select(m => m.Color)),
                Role = invite.Role,
                SortOrder = members.Select(m => m.SortOrder).DefaultIfEmpty().Max() + 1,
            });
        }

        await db.SaveChangesAsync(ct);
        await SwitchToAsync(invite.CircleId, ct);
        await transaction.CommitAsync(ct);
        return invite.CircleId;
    }

    // ---- checks ---------------------------------------------------------------------------------------------------------------------------------

    private static Problem? CheckMember(MemberInput input)
        => Check("Name", (input.Name ?? string.Empty).Trim(), 80)
           ?? (!Enum.IsDefined(input.Role) ? Problems.At("Role", "Problem.Choice") : null)
           ?? (input.Birthday is { } day && (day.Year < 1900 || day > DateOnly.FromDateTime(DateTime.UtcNow).AddDays(1)) ? Problems.At("Birthday", "Members.BirthdayInvalid") : null);

    /// <summary>A text that must be there and may not be longer than its column.</summary>
    internal static Problem? Check(string field, string text, int max)
        => text.Length == 0 ? Problems.At(field, "Problem.Required") : text.Length > max ? Problems.At(field, "Problem.TooLong", max) : null;

    /// <summary>The first name of an account: what a family calls somebody.</summary>
    private static string Short(string name)
    {
        var first = name.Trim().Split(' ', 2)[0];
        return first.Length == 0 ? "?" : first.Length > 80 ? first[..80] : first;
    }
}
