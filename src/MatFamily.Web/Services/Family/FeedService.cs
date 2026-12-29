using MatFamily.Data;
using MatFamily.Domain.Calendar;
using MatFamily.Hosting;
using MatFamily.Localization;
using Microsoft.EntityFrameworkCore;

namespace MatFamily.Services;

/// <summary>The calendar address of a member (iCal): what the member sees in the calendar, for the calendar app of a phone or a computer. The key in the address is the only key.</summary>
public sealed class FeedService(MatFamilyDb db, IFamilyHost host)
{
    /// <summary>The feed; null when the key is none (any more).</summary>
    public async Task<string?> WriteAsync(Guid token, DateOnly today, CancellationToken ct = default)
    {
        var member = await db.Members.AsNoTracking().Include(m => m.Circle).FirstOrDefaultAsync(m => m.FeedToken == token && m.PersonId != null && m.Circle!.UpdateState != SoftEntity.Deleted, ct);
        if (member is null || !(await host.PeopleAsync([member.PersonId!.Value], ct)).Any(p => p.IsActive)) // an account that is switched off reads nothing
        {
            return null;
        }

        var from = today.AddYears(-1);
        var events = await db.Events.AsNoTracking().Include(e => e.Changes)
            .Where(e => e.CircleId == member.CircleId && (e.Rule != null || e.EndDate >= from)
                        && (!e.IsPrivate || e.CreateUserId == member.PersonId || e.Members.Any(m => m.MemberId == member.Id)))
            .AsSplitQuery().ToListAsync(ct);
        var members = await db.Members.AsNoTracking().Where(m => m.CircleId == member.CircleId && m.Birthday != null).ToListAsync(ct);
        var language = await db.People.Where(p => p.Id == member.PersonId).Select(p => p.Language).FirstOrDefaultAsync(ct);

        var list = events.Select(e => new FeedEvent($"event-{e.Id}@matfamily", e.Title, e.StartDate, e.StartTime, e.EndDate, e.EndTime, e.Location, e.Notes,
                Repeat.Parse(e.Rule), [.. e.Changes.Select(c => c.Date)], e.UpdateDate))
            .Concat(members.Select(m => new FeedEvent($"birthday-{m.Id}@matfamily", Languages.In(Languages.IsSupported(language) ? language! : Languages.Default, () => Text.T("Calendar.BirthdayOf", m.Name)),
                m.Birthday!.Value, null, m.Birthday.Value, null, null, null, new Repeat(RepeatUnit.Year), [], m.UpdateDate)));
        return ICalendar.Write(member.Circle!.Name, list);
    }
}
