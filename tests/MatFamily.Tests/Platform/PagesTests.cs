using System.Net;
using System.Text.RegularExpressions;
using MatFamily.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MatFamily.Tests.Platform;

/// <summary>The pages from the side of a browser, on a real database: a family from its first page to a full house, and every page with something on it.</summary>
public sealed partial class PagesTests(MatFamilyFactory site) : IClassFixture<MatFamilyFactory>
{
    private readonly AppKit kit = new(site);

    [DbFact]
    public async Task A_family_fills_its_house_and_every_page_shows_it()
    {
        var (id, anna) = await kit.PersonAsync("anna@example.com", "Anna Berg");

        // the first visit asks for the name of the family
        Assert.Equal("/Circle/New", await RedirectAsync(anna.GetAsync("/Home")));
        Assert.Equal("/Circle", await SendAsync(anna, "/Circle/New", new() { ["Name"] = "Familie Berg" }));
        Assert.Contains("Familie Berg", await HtmlAsync(anna, "/Circle"));

        await SendAsync(anna, "/Circle/Member", new() { ["Name"] = "Leo", ["Role"] = "Child", ["Birthday"] = "2019-05-04", ["Color"] = "#1d6fb8" });
        await SendAsync(anna, "/Circle/Invite", new() { ["Role"] = "Adult" });
        await SendAsync(anna, "/Calendar/Edit?date=2027-03-01", new() { ["Title"] = "Zahnarzt", ["AllDay"] = "false", ["StartDate"] = "2027-03-01", ["StartTime"] = "09:00", ["EndDate"] = "2027-03-01", ["EndTime"] = "10:00", ["Repeats"] = "week", ["RepeatEvery"] = "2", ["ReminderMinutes"] = "60" });
        await SendAsync(anna, "/Lists/Edit", new() { ["Name"] = "Urlaub", ["Kind"] = "Other", ["Color"] = "#2e7d4f" });
        await SendAsync(anna, "/Recipes/Edit", new() { ["Name"] = "Pfannkuchen", ["Ingredients"] = "250 g Mehl\n3 Eier", ["Steps"] = "Rühren\nBacken", ["Servings"] = "4", ["Minutes"] = "20" });

        var ids = await kit.WithAsync(async s =>
        {
            var db = s.GetRequiredService<MatFamilyDb>();
            var circle = await db.Members.Where(m => m.PersonId == id).Select(m => m.CircleId).SingleAsync();
            return (Circle: circle, List: await db.Lists.Where(l => l.CircleId == circle && l.Kind == ListKind.Tasks).Select(l => l.Id).SingleAsync(),
                Event: await db.Events.Where(e => e.CircleId == circle).Select(e => e.Id).SingleAsync(), Recipe: await db.Recipes.Where(r => r.CircleId == circle).Select(r => r.Id).SingleAsync(),
                Leo: await db.Members.Where(m => m.CircleId == circle && m.Name == "Leo").Select(m => m.Id).SingleAsync());
        });

        await SendAsync(anna, $"/Lists/View?id={ids.List}", new() { ["text"] = "Müll rausbringen" }, "Add");
        await SendAsync(anna, $"/Meals/Edit?date=2027-03-01&recipe={ids.Recipe}", []);
        await SendAsync(anna, "/Board/New", new() { ["Text"] = "Hallo Familie" });
        var (item, meal, post) = await kit.WithAsync(async s =>
        {
            var db = s.GetRequiredService<MatFamilyDb>();
            return (await db.Items.Where(i => i.ListId == ids.List).Select(i => i.Id).SingleAsync(), await db.Meals.Where(m => m.CircleId == ids.Circle).Select(m => m.Id).SingleAsync(),
                await db.Posts.Where(p => p.CircleId == ids.Circle).Select(p => p.Id).SingleAsync());
        });

        Dictionary<string, string> pages = new()
        {
            ["/Home"] = "Hallo Familie",
            ["/Calendar?date=2027-03-01"] = "Zahnarzt",
            ["/Calendar?date=2027-03-01&view=week"] = "Zahnarzt",
            ["/Calendar?date=2027-03-01&view=agenda"] = "Zahnarzt",
            [$"/Calendar/Event?id={ids.Event}&date=2027-03-15"] = "Zahnarzt",
            [$"/Calendar/Edit?id={ids.Event}&date=2027-03-15"] = "Zahnarzt",
            ["/Lists"] = "Urlaub",
            [$"/Lists/View?id={ids.List}"] = "Müll rausbringen",
            [$"/Lists/Edit?id={ids.List}"] = "name=\"Name\"",
            [$"/Lists/Item?id={item}"] = "Müll rausbringen",
            ["/Meals?date=2027-03-01"] = "Pfannkuchen",
            [$"/Meals/Edit?id={meal}"] = "name=\"Kind\"",
            ["/Meals/Shop?date=2027-03-01"] = "Mehl",
            ["/Recipes"] = "Pfannkuchen",
            ["/Recipes?q=eier"] = "Pfannkuchen",
            ["/Recipes?q=nichts"] = "/Recipes",
            [$"/Recipes/View?id={ids.Recipe}&servings=8"] = "500 g",
            [$"/Recipes/Edit?id={ids.Recipe}"] = "250 g Mehl",
            ["/Board"] = "Hallo Familie",
            ["/Board/New"] = "name=\"Text\"",
            [$"/Board/Post?id={post}"] = "Hallo Familie",
            ["/Circle"] = "/Join/",
            ["/Circle/Edit"] = "Familie Berg",
            ["/Circle/New"] = "name=\"Name\"",
            ["/Circle/Invite"] = "Leo",
            [$"/Circle/Member?id={ids.Leo}"] = "2019-05-04",
            ["/Account"] = "Anna Berg",
            ["/Account/Notifications"] = "name=\"Digest\"",
            ["/Account/Feed"] = "<form",
            ["/Account/Apps"] = "<h1",
            ["/Account/Data"] = "<form",
            ["/Account/Password"] = "<form",
        };
        foreach (var (path, expected) in pages)
        {
            Assert.True((await HtmlAsync(anna, path)).Contains(expected, StringComparison.Ordinal), path + " does not show " + expected);
        }

        // the second person comes through the address of the invitation, with an account of their own
        var link = JoinRegex().Match(await HtmlAsync(anna, "/Circle")).Value;
        var (_, ben) = await kit.PersonAsync("ben@example.com", "Ben Berg");
        Assert.Contains("Familie Berg", await HtmlAsync(ben, link));
        Assert.Equal("/Home", await SendAsync(ben, link, []));
        Assert.Contains("Hallo Familie", await HtmlAsync(ben, "/Board"));

        // checking off from the list, and a like, without a script
        await SendAsync(ben, $"/Lists/View?id={ids.List}", new() { ["item"] = item.ToString(System.Globalization.CultureInfo.InvariantCulture) }, "Check");
        await SendAsync(ben, $"/Board/Post?id={post}", new() { ["on"] = "true" }, "Like");
        Assert.True(await kit.WithAsync(s => s.GetRequiredService<MatFamilyDb>().Items.AnyAsync(i => i.Id == item && i.IsDone)));
        Assert.Equal(1, await kit.WithAsync(s => s.GetRequiredService<MatFamilyDb>().Set<PostLike>().CountAsync(l => l.PostId == post)));

        // somebody else sees none of it: the pages answer as if it were not there
        var (_, eve) = await kit.PersonAsync("eve@example.com", "Eve");
        await SendAsync(eve, "/Circle/New", new() { ["Name"] = "Andere" });
        foreach (var path in new[] { $"/Calendar/Event?id={ids.Event}", $"/Lists/View?id={ids.List}", $"/Lists/Item?id={item}", $"/Recipes/View?id={ids.Recipe}", $"/Board/Post?id={post}" })
        {
            Assert.Equal(HttpStatusCode.NotFound, (await eve.GetAsync(path)).StatusCode);
        }
    }

    [DbFact]
    public async Task The_administration_shows_its_pages()
    {
        var (id, admin) = await kit.PersonAsync();
        foreach (var path in new[] { "/Admin/Users", "/Admin/Users?q=admin&role=admin&state=active&sort=login&dir=desc", $"/Admin/Users/Edit?id={id}", "/Admin/Users/Edit", "/Admin/System", "/Admin/Connections" })
        {
            Assert.Contains("<h1", await HtmlAsync(admin, path));
        }
    }

    private static async Task<string> HtmlAsync(Browser browser, string path)
    {
        var response = await browser.GetAsync(path);
        var html = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path}: {(int)response.StatusCode} {html[..Math.Min(html.Length, 600)]}");
        return WebUtility.HtmlDecode(html);
    }

    /// <summary>Fills in the form of a page and sends it; answers where it leads.</summary>
    private static async Task<string> SendAsync(Browser browser, string path, Dictionary<string, string> values, string? handler = null)
    {
        var raw = await (await browser.GetAsync(path)).Content.ReadAsStringAsync();
        var fields = handler is null ? PageForm.Read(raw, "method=\"post\" ") : [];
        fields["__RequestVerificationToken"] = Browser.Antiforgery(raw);
        foreach (var (key, value) in values)
        {
            fields[key] = value;
        }

        return await RedirectAsync(browser.PostAsync(handler is null ? path : path + "&handler=" + handler, fields), path);
    }

    private static async Task<string> RedirectAsync(Task<HttpResponseMessage> sent, string? path = null)
    {
        var response = await sent;
        var html = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == HttpStatusCode.Redirect, $"{path}: {(int)response.StatusCode} {ErrorRegex().Match(html).Value}");
        return Browser.PathOf(response.Headers.Location!);
    }

    [GeneratedRegex("/Join/[0-9a-f-]{36}")]
    private static partial Regex JoinRegex();

    [GeneratedRegex("<(ul|div|p)[^>]*(mat-error|alert|summary)[^>]*>.{0,400}", RegexOptions.Singleline)]
    private static partial Regex ErrorRegex();
}
