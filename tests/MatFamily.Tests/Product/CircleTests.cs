using MatFamily.Data;
using MatFamily.Services;
using MatFamily.Tests.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MatFamily.Tests.Product;

/// <summary>Circles, members, roles and invitations: who sees what, and who may do what.</summary>
public sealed class CircleTests(FamilyDb db) : IClassFixture<FamilyDb>
{
    [DbFact]
    public async Task Who_makes_a_circle_administers_it_and_finds_two_lists()
    {
        var f = await db.NewAsync();
        var (role, lists) = await f.DoAsync(f.Anna, async (s, c) => (c.Me.Role, await s.GetRequiredService<ListService>().ListsAsync(c)));
        Assert.Equal(MemberRole.Admin, role);
        Assert.Equal([ListKind.Shopping, ListKind.Tasks], lists.Select(l => l.Kind));
    }

    [DbFact]
    public async Task A_stranger_gets_no_context_and_nothing_of_the_circle()
    {
        var f = await db.NewAsync();
        var other = await db.NewAsync();
        Assert.Null(await f.AsAsync(other.Anna, s => s.GetRequiredService<CircleService>().ContextAsync(f.CircleId)));
        Assert.False(await f.AsAsync(other.Anna, s => s.GetRequiredService<CircleService>().SwitchAsync(f.CircleId)));

        // an id of another circle is not there, whoever asks
        var list = await f.DoAsync(f.Anna, async (s, c) => (await s.GetRequiredService<ListService>().ListsAsync(c))[0].Id);
        Assert.Null(await other.DoAsync<ListService, FamilyList?>(other.Anna, (s, c) => s.FindAsync(c, list)));
        Assert.True((await other.DoAsync<ListService, Outcome<List<ListItem>>>(other.Anna, (s, c) => s.AddAsync(c, list, "Milk"))).Problem?.NotFound);
    }

    [DbFact]
    public async Task An_invitation_works_once()
    {
        var f = await db.NewAsync();
        var token = await f.DoAsync(f.Anna, async (s, c) => (await s.GetRequiredService<CircleService>().InviteAsync(c, MemberRole.Child, null)).Value!.Token);
        var ben = await f.PersonAsync("Ben");
        var eve = await f.PersonAsync("Eve");

        var info = await f.AsAsync(ben, s => s.GetRequiredService<CircleService>().LookAsync(token));
        Assert.Equal(("Home", "Anna", false), (info!.CircleName, info.InvitedBy, info.AlreadyMember));

        Assert.Null((await f.AsAsync(ben, s => s.GetRequiredService<CircleService>().JoinAsync(token))).Problem);
        Assert.NotNull((await f.AsAsync(eve, s => s.GetRequiredService<CircleService>().JoinAsync(token))).Problem);
        Assert.Equal(MemberRole.Child, await f.DoAsync(ben, (_, c) => Task.FromResult(c.Me.Role)));
    }

    [DbFact]
    public async Task Two_people_with_the_same_link_do_not_both_get_in()
    {
        var f = await db.NewAsync();
        var token = await f.DoAsync(f.Anna, async (s, c) => (await s.GetRequiredService<CircleService>().InviteAsync(c, MemberRole.Adult, null)).Value!.Token);
        var people = new[] { await f.PersonAsync("Ben"), await f.PersonAsync("Eve"), await f.PersonAsync("Kim") };

        // the host says who acts when the work starts: the scopes are made one after the other, the joins run together
        var joins = new List<Task<Outcome<long>>>();
        foreach (var p in people)
        {
            db.Product.Host.As(p);
            var scope = db.Product.Services.CreateAsyncScope();
            var service = scope.ServiceProvider.GetRequiredService<CircleService>();
            Assert.Equal(p, scope.ServiceProvider.GetRequiredService<CurrentPerson>().RequiredId);
            joins.Add(service.JoinAsync(token));
        }

        var results = await Task.WhenAll(joins);
        Assert.Single(results, r => r.Problem is null);
        Assert.Equal(2, await f.DoAsync(f.Anna, (_, c) => Task.FromResult(c.Members.Count)));
    }

    [DbFact]
    public async Task An_invitation_for_a_member_gives_them_the_account()
    {
        var f = await db.NewAsync();
        var child = await f.DoAsync(f.Anna, async (s, c) => (await s.GetRequiredService<CircleService>().AddMemberAsync(c, new MemberInput("Leo", null, MemberRole.Child, new DateOnly(2019, 5, 4)))).Value!.Id);
        var token = await f.DoAsync(f.Anna, async (s, c) => (await s.GetRequiredService<CircleService>().InviteAsync(c, MemberRole.Adult, child)).Value!.Token);
        var leo = await f.PersonAsync("Leonard");
        Assert.Null((await f.AsAsync(leo, s => s.GetRequiredService<CircleService>().JoinAsync(token))).Problem);
        var me = await f.DoAsync(leo, (_, c) => Task.FromResult(c.Me));
        Assert.Equal((child, "Leo", new DateOnly(2019, 5, 4)), (me.Id, me.Name, me.Birthday));

        // and now there is an account: no second invitation for them
        Assert.NotNull((await f.DoAsync<CircleService, Outcome<Invite>>(f.Anna, (s, c) => s.InviteAsync(c, MemberRole.Adult, child))).Problem);
    }

    [DbFact]
    public async Task A_withdrawn_or_old_invitation_is_over()
    {
        var f = await db.NewAsync();
        var ben = await f.PersonAsync("Ben");
        var invite = await f.DoAsync(f.Anna, async (s, c) => (await s.GetRequiredService<CircleService>().InviteAsync(c, MemberRole.Adult, null)).Value!);
        Assert.Null(await f.DoAsync<CircleService, Problem?>(f.Anna, (s, c) => s.RevokeAsync(c, invite.Id)));
        Assert.Null(await f.AsAsync(ben, s => s.GetRequiredService<CircleService>().LookAsync(invite.Token)));

        var late = await f.DoAsync(f.Anna, async (s, c) => (await s.GetRequiredService<CircleService>().InviteAsync(c, MemberRole.Adult, null)).Value!);
        await f.AsAsync(f.Anna, s => s.GetRequiredService<MatFamilyDb>().Invites.Where(i => i.Id == late.Id).ExecuteUpdateAsync(x => x.SetProperty(i => i.ExpiresDate, DateTime.UtcNow.AddMinutes(-1))));
        Assert.Null(await f.AsAsync(ben, s => s.GetRequiredService<CircleService>().LookAsync(late.Token)));
        Assert.NotNull((await f.AsAsync(ben, s => s.GetRequiredService<CircleService>().JoinAsync(late.Token))).Problem);
    }

    [DbFact]
    public async Task Only_an_administrator_changes_the_circle_and_its_members()
    {
        var f = await db.NewAsync();
        var ben = await f.JoinedAsync("Ben", MemberRole.Adult);
        Assert.True((await f.DoAsync<CircleService, Outcome<Circle>>(ben, (s, c) => s.UpdateAsync(c, "Mine", null))).Problem?.Forbidden);
        Assert.True((await f.DoAsync<CircleService, Outcome<Invite>>(ben, (s, c) => s.InviteAsync(c, MemberRole.Admin, null))).Problem?.Forbidden);
        Assert.True((await f.DoAsync<CircleService, Problem?>(ben, (s, c) => s.DeleteAsync(c)))?.Forbidden);
        var anna = await f.DoAsync(ben, (_, c) => Task.FromResult(c.Members.Single(m => m.PersonId == f.Anna).Id));
        Assert.True((await f.DoAsync<CircleService, Problem?>(ben, (s, c) => s.RemoveMemberAsync(c, anna)))?.Forbidden);

        // nobody gives themselves more rights
        var mine = await f.DoAsync(ben, (_, c) => Task.FromResult(c.Me.Id));
        var saved = await f.DoAsync<CircleService, Outcome<Member>>(ben, (s, c) => s.UpdateMemberAsync(c, mine, new MemberInput("Benny", "#2e7d4f", MemberRole.Admin, null)));
        Assert.True(saved.Problem is not null || saved.Value!.Role == MemberRole.Adult);
    }

    [DbFact]
    public async Task The_last_administrator_stays_one_and_a_removed_member_is_out()
    {
        var f = await db.NewAsync();
        var ben = await f.JoinedAsync("Ben", MemberRole.Adult);
        var (anna, benMember) = await f.DoAsync(f.Anna, (_, c) => Task.FromResult((c.Me.Id, c.Members.Single(m => m.PersonId == ben).Id)));
        Assert.NotNull((await f.DoAsync<CircleService, Outcome<Member>>(f.Anna, (s, c) => s.UpdateMemberAsync(c, anna, new MemberInput("Anna", null, MemberRole.Adult, null)))).Problem);
        Assert.NotNull(await f.DoAsync<CircleService, Problem?>(f.Anna, (s, c) => s.RemoveMemberAsync(c, anna)));
        Assert.Null(await f.DoAsync<CircleService, Problem?>(f.Anna, (s, c) => s.RemoveMemberAsync(c, benMember)));
        Assert.Null(await f.AsAsync(ben, s => s.GetRequiredService<CircleService>().ContextAsync(f.CircleId)));

        // what they wrote keeps the name; coming back is a new member
        Assert.Equal("Ben", await f.DoAsync(f.Anna, (_, c) => Task.FromResult(c.Who(benMember)?.Name)));
    }

    [DbFact]
    public async Task Erasing_an_account_hands_the_circle_on_or_takes_it_along()
    {
        var f = await db.NewAsync();
        var ben = await f.JoinedAsync("Ben", MemberRole.Adult);
        await f.AsAsync(f.Anna, async s => { await s.GetRequiredService<PersonDataService>().EraseAsync(f.Anna); return 0; });
        Assert.Equal(MemberRole.Admin, await f.DoAsync(ben, (_, c) => Task.FromResult(c.Me.Role)));

        await f.AsAsync(ben, async s => { await s.GetRequiredService<PersonDataService>().EraseAsync(ben); return 0; });
        Assert.False(await f.AsAsync(ben, s => s.GetRequiredService<MatFamilyDb>().Circles.IgnoreQueryFilters().AnyAsync(c => c.Id == f.CircleId)));
    }

    /// <summary>The host forgot an account without telling MatFamily: the housekeeping erases what is left of it, but never because the host names nobody at all.</summary>
    [DbFact]
    public async Task The_housekeeping_erases_who_the_host_no_longer_knows()
    {
        var f = await db.NewAsync();
        var ben = await f.JoinedAsync("Ben", MemberRole.Admin);
        var host = db.Product.Host.People;
        var all = host.ToDictionary();
        Task<int> CleanAsync(int days) => f.AsAsync(ben, async s => (await s.GetRequiredService<FamilyHousekeeping>().CleanUpAsync(DateTime.UtcNow.AddDays(days))).People);
        Task<bool> HasAsync(long person) => f.AsAsync(ben, s => s.GetRequiredService<MatFamilyDb>().People.AnyAsync(p => p.Id == person));
        await CleanAsync(2); // whom the tests before left behind
        try
        {
            host.Clear();
            Assert.Equal(0, await CleanAsync(2));
            foreach (var (id, person) in all.Where(p => p.Key != f.Anna))
            {
                host[id] = person;
            }

            Assert.Equal(0, await CleanAsync(0)); // made today: the account may not be there yet
            Assert.True(await HasAsync(f.Anna));
            Assert.Equal(1, await CleanAsync(2));
            Assert.Equal((false, true), (await HasAsync(f.Anna), await HasAsync(ben)));
            Assert.Equal(MemberRole.Admin, await f.DoAsync(ben, (_, c) => Task.FromResult(c.Me.Role)));
        }
        finally
        {
            foreach (var (id, person) in all)
            {
                host[id] = person;
            }
        }
    }
}
