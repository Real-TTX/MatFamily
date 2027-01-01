using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using MatCloud.Modules;
using MatFamily.Data;
using MatFamily.Hosting;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MatFamily.CloudModule.Tests;

/// <summary>MatFamily as MatCloud's module, in a host that behaves as the contract says: its addresses, who gets in, the borders between accounts, the space, the export and the end of an account.</summary>
public sealed partial class FamilyModuleTests : IAsyncLifetime
{
    private const string Api = "/api/v1/family/";

    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    private string? _connection;
    private WebApplication _app = null!;
    private FakeCloud _cloud = null!;

    public async Task InitializeAsync()
    {
        if (TestDb.Admin is null)
        {
            return;
        }

        _connection = await TestDb.CreateAsync();
        (_app, _cloud) = await FakeCloud.StartAsync(_connection, Path.Combine(Path.GetTempPath(), "matfamily-module"));
        _cloud.Add(1, "Anna");
        _cloud.Add(2, "Ben");
        _cloud.Add(3, "Eve");
    }

    public async Task DisposeAsync()
    {
        if (_connection is not null)
        {
            await _app.DisposeAsync();
            await TestDb.DropAsync(_connection);
        }
    }

    [Fact]
    public void The_module_names_itself_and_needs_the_contract_only()
    {
        var module = new FamilyModule();
        Assert.Equal(("family", "/Family", "_FamilyCloudMenu"), (module.AppId, module.Home, module.MenuPartial));
        var references = typeof(FamilyModule).Assembly.GetReferencedAssemblies().Select(a => a.Name!).ToList();
        Assert.Equal(["MatCloud.Modules"], references.Where(r => r.StartsWith("MatCloud", StringComparison.Ordinal)));
        Assert.DoesNotContain(typeof(MatFamilyWeb).Assembly.GetReferencedAssemblies(), a => a.Name!.StartsWith("MatCloud", StringComparison.Ordinal));
        using var db = new MatFamilyDb(new DbContextOptionsBuilder<MatFamilyDb>().UseNpgsql("Host=x").Options);
        Assert.All(db.Model.GetEntityTypes(), t => Assert.Equal("matfamily", t.GetSchema()));
    }

    [Fact]
    public void Every_page_lives_in_a_folder_of_its_own()
        // two modules with a page or a partial at the same path would hide each other in MatCloud
        => Assert.All(MatFamilyWeb.PageNames, name => Assert.StartsWith("/Family/", name));

    [DbFact]
    public async Task The_pages_live_under_Family_and_lead_nowhere_else()
    {
        var anna = Browser(1);
        Assert.Equal("/Family/Home", (await anna.GetAsync("/Family")).Headers.Location!.OriginalString);
        Assert.Equal("/Family/Circle/New", (await anna.GetAsync("/Family/Home")).Headers.Location!.OriginalString);
        var (_, circle) = await FamilyAsync(1);
        await SendAsync(Device(1), HttpMethod.Post, circle + "/invites", new { role = "adult" }, HttpStatusCode.Created);

        foreach (var path in new[] { "Home", "Calendar", "Calendar/Edit", "Lists", "Lists/Edit", "Meals", "Meals/Edit", "Recipes", "Recipes/Edit", "Board", "Board/New", "Circle", "Circle/Edit", "Circle/New", "Circle/Invite", "Circle/Member", "Account/Notifications", "Account/Feed", "Data" })
        {
            var response = await anna.GetAsync("/Family/" + path);
            var html = await response.Content.ReadAsStringAsync();
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"{path}: {(int)response.StatusCode} {html[..Math.Min(400, html.Length)]}");
            foreach (var link in LinkRegex().Matches(html).Select(m => WebUtility.HtmlDecode(m.Groups[1].Value)))
            {
                Assert.True(link.StartsWith("/Family", StringComparison.Ordinal) || link.StartsWith("/_content/", StringComparison.Ordinal) || link.StartsWith("/live/family", StringComparison.Ordinal)
                    || link == "/Apps/Detail?id=family", $"{path} leads to {link}");
            }

            Assert.DoesNotContain("Cloud.Data.", html, StringComparison.Ordinal); // every text of the adapter is there
            Assert.Contains("data-matfamily-worker=\"/Family/sw.js\"", html, StringComparison.Ordinal);
        }

        Assert.Contains("https://cloud.example.com/Family/Join/", await anna.GetStringAsync("/Family/Circle"), StringComparison.Ordinal);
        var worker = await Browser(null).GetAsync("/Family/sw.js");
        Assert.Equal("text/javascript", worker.Content.Headers.ContentType!.MediaType);
        var script = await worker.Content.ReadAsStringAsync();
        Assert.Contains("showNotification", script, StringComparison.Ordinal);
        Assert.Contains("data-from=", script, StringComparison.Ordinal); // the offline page knows where it goes back to
    }

    [DbFact]
    public async Task Only_who_belongs_there_gets_in()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Browser(null).GetAsync("/Family/Home")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Browser(null).GetAsync("/Family")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Browser(null).GetAsync("/live/family/push/key")).StatusCode);

        // the API for apps: no browser, no other app; and a device has no pages
        Assert.Equal(HttpStatusCode.Unauthorized, (await Browser(1).GetAsync(Api + "me")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Device(1, "do").GetAsync(Api + "me")).StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, (await Device(1).GetAsync("/Family/Home")).StatusCode);
        Assert.Equal("Anna", (string)(await GetAsync(Device(1), "me"))["person"]!["name"]!);

        // the app switched off by the administration
        _cloud.Enabled = false;
        Assert.Equal(HttpStatusCode.NotFound, (await Browser(1).GetAsync("/Family/Home")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Browser(1).GetAsync("/live/family/push/key")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Device(1).GetAsync(Api + "me")).StatusCode);
    }

    [DbFact]
    public async Task Nobody_sees_the_circle_of_somebody_else()
    {
        var (app, circle) = await FamilyAsync(1);
        var lists = (await GetAsync(app, circle + "/lists")).AsArray();
        var list = (long)lists[0]!["id"]!;
        await SendAsync(app, HttpMethod.Post, $"{circle}/lists/{list}/items", new { text = "Milch" }, HttpStatusCode.Created);
        var entry = (long)await SendAsync(app, HttpMethod.Post, circle + "/events", new { title = "Zahnarzt", start = "2027-03-01" }, HttpStatusCode.Created).ContinueWith(t => t.Result["id"]!);
        var recipe = (long)await SendAsync(app, HttpMethod.Post, circle + "/recipes", new { name = "Pfannkuchen", ingredients = "Mehl" }, HttpStatusCode.Created).ContinueWith(t => t.Result["id"]!);
        var post = await PhotoPostAsync(app, circle);
        var (postId, photo) = ((long)post["id"]!, (long)post["photos"]!.AsArray()[0]!["id"]!);
        var feed = new Uri((string)(await SendAsync(app, HttpMethod.Post, circle + "/feed", new { }))["url"]!).AbsolutePath;
        Assert.StartsWith("/api/v1/family/calendar/", feed, StringComparison.Ordinal);
        Assert.Contains("Zahnarzt", await Browser(null).GetStringAsync(feed), StringComparison.Ordinal);

        // Eve has a circle of her own, and an account in the same MatCloud: as an app and in the browser nothing of Anna's is there
        var (eve, evesCircle) = await FamilyAsync(3);
        foreach (var path in new[] { string.Empty, "/home", "/events", $"/events/{entry}", "/lists", $"/lists/{list}", "/tasks", "/recipes", $"/recipes/{recipe}", "/meals", "/posts", $"/posts/{postId}", "/invites" })
        {
            Assert.True((await eve.GetAsync(Api + circle + path)).StatusCode == HttpStatusCode.NotFound, circle + path);
        }

        // nor through her own circle with the number of a record of Anna's
        foreach (var path in new[] { $"/events/{entry}", $"/lists/{list}", $"/recipes/{recipe}", $"/posts/{postId}" })
        {
            Assert.True((await eve.GetAsync(Api + evesCircle + path)).StatusCode == HttpStatusCode.NotFound, evesCircle + path);
        }

        Assert.Equal(HttpStatusCode.NotFound, (await eve.GetAsync($"{Api}photos/{photo}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await eve.PostAsJsonAsync($"{Api}{circle}/lists/{list}/items", new { text = "x" })).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await eve.DeleteAsync(Api + circle)).StatusCode);
        foreach (var path in new[] { $"/Family/Calendar/Event?id={entry}", $"/Family/Lists/View?id={list}", $"/Family/Recipes/View?id={recipe}", $"/Family/Board/Post?id={postId}", $"/live/family/photos/{photo}" })
        {
            Assert.True((await Browser(3).GetAsync(path)).StatusCode == HttpStatusCode.NotFound, path);
            Assert.True((await Browser(1).GetAsync(path)).StatusCode == HttpStatusCode.OK, path);
        }

        // the browser keeps the picture, but asks every time: the right ETag alone opens nothing for a stranger
        foreach (var (anna, other, path) in new[] { (Browser(1), Browser(3), $"/live/family/photos/{photo}"), (app, eve, $"{Api}photos/{photo}") })
        {
            var shown = await anna.GetAsync(path);
            Assert.Equal((HttpStatusCode.OK, true, true), (shown.StatusCode, shown.Headers.CacheControl!.Private, shown.Headers.CacheControl.NoCache));
            Assert.Null(shown.Headers.CacheControl.MaxAge);
            Assert.Equal(HttpStatusCode.NotModified, await AgainAsync(anna, path, shown.Headers.ETag!));
            Assert.Equal(HttpStatusCode.NotFound, await AgainAsync(other, path, shown.Headers.ETag!));
        }

        // an invitation is the only way in
        await JoinAsync(app, circle, 2);
        Assert.Equal("Milch", (string)(await GetAsync(Device(2), $"{circle}/lists/{list}"))["items"]!.AsArray()[0]!["text"]!);

        // an account that is switched off: its calendar address is silent
        _cloud.Accounts[1] = _cloud.Accounts[1] with { IsActive = false };
        Assert.Equal(HttpStatusCode.NotFound, (await Browser(null).GetAsync(feed)).StatusCode);
    }

    [DbFact]
    public async Task Photos_count_for_the_plan_of_the_account()
    {
        var (app, circle) = await FamilyAsync(1);
        var before = await UsageAsync(1);
        Assert.Equal(0, (await UsageAsync(3)).Items);
        await PhotoPostAsync(app, circle);
        var after = await UsageAsync(1);
        Assert.True(after.Bytes >= before.Bytes + Png.Length && after.Items >= before.Items + 2 && after.LastChange is not null, $"{before} {after}");
        Assert.Equal(after.Bytes, (await TotalAsync()).Bytes);

        _cloud.Left = 10;
        var refused = await app.PostAsync($"{Api}{circle}/posts", Photo("Zu groß"));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, refused.StatusCode);
        Assert.Contains("Dein Speicher ist voll.", (string)JsonNode.Parse(await refused.Content.ReadAsStringAsync())!["message"]!, StringComparison.Ordinal);
        Assert.Equal(after.Bytes, (await UsageAsync(1)).Bytes);
    }

    [DbFact]
    public async Task The_export_holds_what_is_theirs_and_nothing_of_a_foreign_circle()
    {
        var (app, circle) = await FamilyAsync(1);
        await SendAsync(app, HttpMethod.Post, circle + "/events", new { title = "Zahnarzt", start = "2027-03-01" }, HttpStatusCode.Created);
        await PhotoPostAsync(app, circle);
        var (eve, evesCircle) = await FamilyAsync(3);
        await SendAsync(eve, HttpMethod.Post, evesCircle + "/events", new { title = "Geheimnis", start = "2027-03-01" }, HttpStatusCode.Created);

        var file = await Browser(1).GetAsync("/Family/Data?handler=Export");
        Assert.Equal("application/json", file.Content.Headers.ContentType!.MediaType);
        var export = JsonNode.Parse(await file.Content.ReadAsStringAsync())!.ToJsonString(new System.Text.Json.JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        Assert.All(new[] { "Zahnarzt", "Familie Anna", "Hallo Familie" }, text => Assert.Contains(text, export, StringComparison.Ordinal));
        Assert.DoesNotContain("Geheimnis", export, StringComparison.Ordinal);
    }

    [DbFact]
    public async Task With_the_account_everything_of_it_goes_and_the_others_keep_their_circle()
    {
        // Anna alone in her circle, and with Ben in his
        var (anna, own) = await FamilyAsync(1);
        await PhotoPostAsync(anna, own);
        var (ben, shared) = await FamilyAsync(2);
        await JoinAsync(ben, shared, 1);
        await SendAsync(anna, HttpMethod.Post, shared + "/posts", new { text = "Von Anna" }, HttpStatusCode.Created);
        await SendAsync(ben, HttpMethod.Post, shared + "/posts", new { text = "Von Ben" }, HttpStatusCode.Created);

        using (var scope = _app.Services.CreateScope())
        {
            await new FamilyModule().DeleteDataAsync(scope.ServiceProvider, 1, CancellationToken.None);
        }

        _cloud.Accounts.Remove(1);
        using (var scope = _app.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<MatFamilyDb>();
            Assert.False(await db.People.IgnoreQueryFilters().AnyAsync(p => p.Id == 1));
            Assert.False(await db.Members.IgnoreQueryFilters().AnyAsync(m => m.PersonId == 1));
            Assert.Equal(1, await db.Circles.IgnoreQueryFilters().CountAsync());
            Assert.Equal(0, await db.Photos.IgnoreQueryFilters().CountAsync());
        }

        Assert.Equal(0, (await UsageAsync(1)).Bytes);
        var left = (await GetAsync(ben, shared + "/posts")).ToJsonString();
        Assert.Contains("Von Ben", left, StringComparison.Ordinal);
    }

    /// <summary>The app opens with several requests at once, all of an account MatFamily has never seen.</summary>
    [DbFact]
    public async Task The_first_requests_of_an_account_may_come_side_by_side()
    {
        for (var id = 10; id < 14; id++)
        {
            _cloud.Add(id, "New" + id);
            var account = id;
            var answers = await Task.WhenAll(Enumerable.Range(0, 8).Select(i => i % 2 == 0 ? Device(account).GetAsync(Api + "me") : Browser(account).GetAsync("/Family/Circle/New")));
            Assert.All(answers, a => Assert.Equal(HttpStatusCode.OK, a.StatusCode));
        }

        using var scope = _app.Services.CreateScope();
        Assert.Equal(4, await scope.ServiceProvider.GetRequiredService<MatFamilyDb>().People.CountAsync(p => p.Id >= 10));
    }

    [DbFact]
    public async Task Too_many_calls_are_answered_as_the_description_says_and_the_host_keeps_its_own_answer()
    {
        var anna = Device(1);
        HttpResponseMessage last;
        var calls = 0;
        do
        {
            last = await anna.GetAsync(Api + "me");
            calls++;
        }
        while (last.StatusCode == HttpStatusCode.OK && calls < 1300); // a new minute may begin in between

        Assert.Equal((HttpStatusCode.TooManyRequests, true), (last.StatusCode, calls > 600));
        var text = await last.Content.ReadAsStringAsync();
        Assert.True(text.StartsWith('{'), text);
        var answer = JsonNode.Parse(text)!;
        Assert.Equal("rate_limited", (string)answer["error"]!);
        Assert.Contains("Anfragen", (string)answer["message"]!, StringComparison.Ordinal); // in the language the device asks for
        Assert.DoesNotContain("MatCloud", (string)answer["message"]!, StringComparison.Ordinal);

        await anna.GetAsync("/host");
        last = await anna.GetAsync("/host");
        Assert.Equal((HttpStatusCode.TooManyRequests, "MatCloud: zu viele Anfragen."), (last.StatusCode, await last.Content.ReadAsStringAsync()));
    }

    [DbFact]
    public async Task What_the_app_API_does_not_know_is_not_found()
    {
        foreach (var (method, path) in new[] { (HttpMethod.Get, "nothing/here"), (HttpMethod.Get, "circles/abc"), (HttpMethod.Patch, "me") })
        {
            Assert.Equal("not_found", (string)(await SendAsync(Device(1), method, path, null, HttpStatusCode.NotFound))["error"]!);
            Assert.Equal(HttpStatusCode.Unauthorized, (await Browser(null).SendAsync(new HttpRequestMessage(method, Api + path))).StatusCode);
        }
    }

    [DbFact]
    public async Task Switched_off_the_app_is_closed_for_the_notifications_too()
    {
        using var scope = _app.Services.CreateScope();
        var host = scope.ServiceProvider.GetRequiredService<IFamilyHost>();
        Assert.True(await host.IsOpenAsync());
        _cloud.Enabled = false;
        Assert.False(await host.IsOpenAsync());
    }

    [DbFact]
    public async Task The_housekeeping_runs_without_anybody_signed_in()
    {
        await FamilyAsync(1);
        using var scope = _app.Services.CreateScope();
        Assert.True(await new FamilyModule().MaintainAsync(scope.ServiceProvider, CancellationToken.None) >= 0);
    }

    /// <summary>An account with a circle of its own.</summary>
    private async Task<(HttpClient App, string Circle)> FamilyAsync(long id)
    {
        var app = Device(id);
        var circle = await SendAsync(app, HttpMethod.Post, "circles", new { name = "Familie " + _cloud.Accounts[id].DisplayName }, HttpStatusCode.Created);
        return (app, $"circles/{(long)circle["id"]!}");
    }

    private async Task JoinAsync(HttpClient app, string circle, long id)
    {
        var invite = await SendAsync(app, HttpMethod.Post, circle + "/invites", new { role = "adult" }, HttpStatusCode.Created);
        var token = Regex.Match(invite.ToJsonString(), "[0-9a-f]{8}-[0-9a-f-]{27}").Value;
        await SendAsync(Device(id), HttpMethod.Post, $"invites/{token}/join", new { });
    }

    private static async Task<JsonNode> PhotoPostAsync(HttpClient app, string circle)
    {
        var made = await app.PostAsync($"{Api}{circle}/posts", Photo("Hallo Familie"));
        var text = await made.Content.ReadAsStringAsync();
        Assert.True(made.StatusCode == HttpStatusCode.Created, text);
        return JsonNode.Parse(text)!;
    }

    private static MultipartFormDataContent Photo(string text)
    {
        var picture = new ByteArrayContent(Png);
        picture.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        return new MultipartFormDataContent { { new StringContent(text), "text" }, { picture, "photos", "bild.png" } };
    }

    private async Task<AppUsage> UsageAsync(long id)
    {
        using var scope = _app.Services.CreateScope();
        return await new FamilyModule().UsageAsync(scope.ServiceProvider, id, CancellationToken.None);
    }

    private async Task<AppUsage> TotalAsync()
    {
        using var scope = _app.Services.CreateScope();
        return await new FamilyModule().TotalUsageAsync(scope.ServiceProvider, CancellationToken.None);
    }

    private HttpClient Browser(long? id)
    {
        var client = _app.GetTestClient();
        if (id is { } user)
        {
            client.DefaultRequestHeaders.Add("X-User", user.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }

        return client;
    }

    private HttpClient Device(long id, string app = "family")
    {
        var client = Browser(id);
        client.DefaultRequestHeaders.Add("X-Device", "iPhone");
        client.DefaultRequestHeaders.Add("X-App", app);
        client.DefaultRequestHeaders.AcceptLanguage.ParseAdd("de");
        return client;
    }

    /// <summary>Asks for something the browser already has.</summary>
    private static async Task<HttpStatusCode> AgainAsync(HttpClient who, string path, EntityTagHeaderValue tag)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.IfNoneMatch.Add(tag);
        return (await who.SendAsync(request)).StatusCode;
    }

    private static Task<JsonNode> GetAsync(HttpClient app, string path) => SendAsync(app, HttpMethod.Get, path, null);

    private static async Task<JsonNode> SendAsync(HttpClient app, HttpMethod method, string path, object? body, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var response = await app.SendAsync(new HttpRequestMessage(method, Api + path) { Content = body is null ? null : JsonContent.Create(body) });
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected, $"{method} {path}: {(int)response.StatusCode} {text}");
        return text.Length == 0 ? new JsonObject() : JsonNode.Parse(text)!;
    }

    [GeneratedRegex("(?:href|src|action)=\"(/[^\"]*)\"")]
    private static partial Regex LinkRegex();
}
