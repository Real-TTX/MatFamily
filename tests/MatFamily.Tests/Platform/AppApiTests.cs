using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;

namespace MatFamily.Tests.Platform;

/// <summary>The API for apps (docs/APP-API.md) as the app for iPhone and the desktop use it: every area once with a real token, and the borders between two families.</summary>
public sealed class AppApiTests(MatFamilyFactory site) : IClassFixture<MatFamilyFactory>
{
    private static readonly byte[] Png = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNk+M9QDwADhgGAWjR9awAAAABJRU5ErkJggg==");

    private readonly AppKit kit = new(site);

    private static string Day(int days) => DateTime.UtcNow.AddDays(days).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>A person with an app and a circle of their own.</summary>
    private async Task<(HttpClient App, string Circle, long Me)> FamilyAsync(string name)
    {
        var (_, browser) = await kit.PersonAsync($"{name.ToLowerInvariant()}-{Guid.NewGuid():N}@example.com", name);
        var app = kit.Client(await kit.TokenAsync(browser, "matfamily-ios", "iPhone"));
        var circle = await SendAsync(app, HttpMethod.Post, "circles", new { name = "Familie " + name, color = "#1d6fb8" }, HttpStatusCode.Created);
        return (app, $"circles/{(long)circle["id"]!}", (long)circle["memberId"]!);
    }

    private static async Task<JsonNode> SendAsync(HttpClient app, HttpMethod method, string path, object? body = null, HttpStatusCode expected = HttpStatusCode.OK)
    {
        var response = await app.SendAsync(new HttpRequestMessage(method, AppKit.Prefix + path) { Content = body is null ? null : AppKit.Json(body) });
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.StatusCode == expected, $"{method} {path}: {(int)response.StatusCode} {text}");
        return text.Length == 0 ? new JsonObject() : JsonNode.Parse(text)!;
    }

    private static Task<JsonNode> GetAsync(HttpClient app, string path) => SendAsync(app, HttpMethod.Get, path);

    [DbFact]
    public async Task Me_names_the_person_the_circles_and_what_the_server_can()
    {
        var (app, circle, me) = await FamilyAsync("Anna");
        var answer = await GetAsync(app, "me");
        Assert.Equal("Anna", (string)answer["person"]!["name"]!);
        Assert.Equal(circle, "circles/" + (long)answer["current"]!);
        Assert.Contains(answer["features"]!.AsArray(), f => (string)f! == "calendar");
        Assert.Equal(13, answer["aisles"]!.AsArray().Count);
        Assert.All(answer["aisles"]!.AsArray(), a => Assert.NotEmpty((string)a!["name"]!));
        var detail = await GetAsync(app, circle);
        Assert.Equal(me, (long)Assert.Single(detail["members"]!.AsArray())!["id"]!);
    }

    /// <summary>What this server does not know is 404 like a record that is not there: 401 would sign out an app that is newer than the server.</summary>
    [DbFact]
    public async Task An_unknown_path_or_method_is_not_found()
    {
        var (app, circle, _) = await FamilyAsync("Otto");
        foreach (var (method, path) in new[] { (HttpMethod.Get, "nothing/here"), (HttpMethod.Get, "circles/abc"), (HttpMethod.Get, circle + "/nothing"), (HttpMethod.Patch, "me"), (HttpMethod.Delete, circle + "/home") })
        {
            Assert.Equal("not_found", (string)(await SendAsync(app, method, path, expected: HttpStatusCode.NotFound))["error"]!);
            Assert.Equal(HttpStatusCode.Unauthorized, (await kit.Client().SendAsync(new HttpRequestMessage(method, AppKit.Prefix + path))).StatusCode);
        }
    }

    /// <summary>A NUL in what an app sends or looks for is left out: PostgreSQL would refuse it, and that was a 500.</summary>
    [DbFact]
    public async Task A_nul_in_a_text_or_a_search_does_no_harm()
    {
        var (app, circle, _) = await FamilyAsync("Nils");
        var made = await SendAsync(app, HttpMethod.Post, circle + "/recipes", new { name = "Waf\0feln", ingredients = "250 g Mehl\0" }, HttpStatusCode.Created);
        Assert.Contains("Waffeln", made.ToJsonString(), StringComparison.Ordinal);
        Assert.Single((await GetAsync(app, circle + "/recipes?q=Waff%00")).AsArray());
        Assert.Single((await GetAsync(app, circle + "/recipes?q=%00")).AsArray());
    }

    [DbFact]
    public async Task A_series_is_made_changed_for_one_day_and_deleted()
    {
        var (app, circle, me) = await FamilyAsync("Ben");
        var made = await SendAsync(app, HttpMethod.Post, circle + "/events",
            new { title = "Training", start = Day(1), startTime = "17:00", endTime = "18:00", rule = "FREQ=DAILY", reminder = 30, members = new[] { me } }, HttpStatusCode.Created);
        var id = (long)made["id"]!;
        var times = (await GetAsync(app, $"{circle}/events?from={Day(1)}&to={Day(3)}")).AsArray();
        Assert.Equal(3, times.Count);
        Assert.All(times, t => Assert.Equal(30, (int)t!["reminder"]!));

        await SendAsync(app, HttpMethod.Put, $"{circle}/events/{id}", new { title = "Match", start = Day(2), startTime = "10:00", endTime = "12:00", date = Day(2), scope = "one" });
        times = (await GetAsync(app, $"{circle}/events?from={Day(1)}&to={Day(3)}")).AsArray();
        Assert.Equal(["Training", "Match", "Training"], times.Select(t => (string)t!["title"]!));

        await SendAsync(app, HttpMethod.Delete, $"{circle}/events/{id}?scope=following&date={Day(3)}", expected: HttpStatusCode.NoContent);
        Assert.Equal(2, (await GetAsync(app, $"{circle}/events?from={Day(1)}&to={Day(9)}")).AsArray().Count);

        var wrong = await SendAsync(app, HttpMethod.Post, circle + "/events", new { title = "", start = Day(1) }, HttpStatusCode.UnprocessableEntity);
        Assert.Equal("title", (string)wrong["field"]!);
        wrong = await SendAsync(app, HttpMethod.Post, circle + "/events", new { title = "x", start = "tomorrow" }, HttpStatusCode.UnprocessableEntity);
        Assert.Equal("start", (string)wrong["field"]!);
    }

    [DbFact]
    public async Task A_shopping_list_is_filled_checked_and_cleared()
    {
        var (app, circle, me) = await FamilyAsync("Clara");
        var lists = (await GetAsync(app, circle + "/lists")).AsArray();
        var shopping = (long)lists.Single(l => (string)l!["kind"]! == "shopping")!["id"]!;
        var list = await SendAsync(app, HttpMethod.Post, $"{circle}/lists/{shopping}/items", new { text = "2 l Milch\nBrot" }, HttpStatusCode.Created);
        var milk = list["items"]!.AsArray().Single(i => (string)i!["text"]! == "Milch")!;
        Assert.Equal("2 l", (string)milk["quantity"]!);
        Assert.Equal(2, list["added"]!.AsArray().Count);
        list = await SendAsync(app, HttpMethod.Post, $"{circle}/lists/{shopping}/items", new { text = "1 l Milch" }, HttpStatusCode.Created);
        Assert.Equal((long)milk["id"]!, (long)Assert.Single(list["added"]!.AsArray())!);
        Assert.True((bool)(await SendAsync(app, HttpMethod.Post, $"{circle}/items/{(long)milk["id"]!}/check", new { done = true }))["done"]!);
        list = await SendAsync(app, HttpMethod.Post, $"{circle}/lists/{shopping}/clear", new { });
        Assert.Equal("Brot", (string)Assert.Single(list["items"]!.AsArray())!["text"]!);

        // a repeating task moves on
        var tasks = (long)lists.Single(l => (string)l!["kind"]! == "tasks")!["id"]!;
        var task = (await SendAsync(app, HttpMethod.Post, $"{circle}/lists/{tasks}/items", new { text = "Müll" }, HttpStatusCode.Created))["items"]![0]!;
        var path = $"{circle}/items/{(long)task["id"]!}";
        await SendAsync(app, HttpMethod.Put, path, new { text = "Müll", assignee = me, due = Day(0), rule = "FREQ=WEEKLY" });
        Assert.Single((await GetAsync(app, circle + "/tasks?mine=true&to=" + Day(1))).AsArray());
        var next = await SendAsync(app, HttpMethod.Post, path + "/check", new { done = true });
        Assert.False((bool)next["done"]!);
        Assert.Equal(Day(7), (string)next["due"]!);
    }

    [DbFact]
    public async Task A_recipe_is_scaled_planned_and_bought()
    {
        var (app, circle, _) = await FamilyAsync("Dora");
        var recipe = await SendAsync(app, HttpMethod.Post, circle + "/recipes", new { name = "Pfannkuchen", servings = 4, ingredients = "250 g Mehl\n3 Eier", steps = "Backen" }, HttpStatusCode.Created);
        var id = (long)recipe["id"]!;
        Assert.Equal(["250 g Mehl", "3 Eier"], recipe["lines"]!.AsArray().Select(l => (string)l!));
        var more = await GetAsync(app, $"{circle}/recipes/{id}?servings=8");
        Assert.Equal(["500 g Mehl", "6 Eier"], more["lines"]!.AsArray().Select(l => (string)l!));
        Assert.Equal("250 g Mehl\n3 Eier", (string)more["ingredients"]!);

        await SendAsync(app, HttpMethod.Post, circle + "/meals", new { date = Day(1), kind = "dinner", recipeId = id }, HttpStatusCode.Created);
        var needs = (await GetAsync(app, $"{circle}/meals/needs?from={Day(0)}&to={Day(6)}")).AsArray().Select(l => (string)l!).ToArray();
        Assert.Equal(2, needs.Length);
        var list = await SendAsync(app, HttpMethod.Post, circle + "/shop", new { lines = needs });
        Assert.Equal(2, list["items"]!.AsArray().Count);
    }

    [DbFact]
    public async Task A_post_with_a_photo_is_liked_and_commented()
    {
        var (app, circle, _) = await FamilyAsync("Emil");
        using var form = new MultipartFormDataContent { { new StringContent("Hallo", Encoding.UTF8), "text" } };
        var picture = new ByteArrayContent(Png);
        picture.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(picture, "photos", "a.png");
        var response = await app.PostAsync(AppKit.Prefix + circle + "/posts", form);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var post = await AppKit.ReadAsync(response);
        var path = $"{circle}/posts/{(long)post["id"]!}";
        var photo = (long)Assert.Single(post["photos"]!.AsArray())!["id"]!;
        Assert.Equal("image/png", (await app.GetAsync($"{AppKit.Prefix}photos/{photo}")).Content.Headers.ContentType!.MediaType);
        Assert.Equal(1, (int)(await SendAsync(app, HttpMethod.Post, path + "/like", new { on = true }))["likes"]!);
        post = await SendAsync(app, HttpMethod.Post, path + "/comments", new { text = "Schön" }, HttpStatusCode.Created);
        Assert.Equal("Schön", (string)Assert.Single(post["comments"]!.AsArray())!["text"]!);
        var home = await GetAsync(app, circle + "/home");
        Assert.Single(home["posts"]!.AsArray());

        // another family sees none of it
        var (other, theirs, _) = await FamilyAsync("Frida");
        foreach (var hidden in new[] { circle, circle + "/home", circle + "/events", circle + "/lists", path, $"photos/{photo}", $"{theirs}/posts/{(long)post["id"]!}" })
        {
            await SendAsync(other, HttpMethod.Get, hidden, expected: HttpStatusCode.NotFound);
        }
    }

    /// <summary>The browser and the app keep a photo, but ask every time: 304 for who may see it, 404 for a stranger with the right ETag and once it is deleted, nothing without a sign-in.</summary>
    [DbFact]
    public async Task A_kept_photo_is_asked_for_again()
    {
        var (_, anna) = await kit.PersonAsync($"anna-{Guid.NewGuid():N}@example.com", "Anna");
        var app = kit.Client(await kit.TokenAsync(anna, "matfamily-ios", "iPhone"));
        var circle = $"circles/{(long)(await SendAsync(app, HttpMethod.Post, "circles", new { name = "Familie Anna", color = "#1d6fb8" }, HttpStatusCode.Created))["id"]!}";
        using var form = new MultipartFormDataContent { { new StringContent("Hallo", Encoding.UTF8), "text" } };
        var picture = new ByteArrayContent(Png);
        picture.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        form.Add(picture, "photos", "a.png");
        var post = await AppKit.ReadAsync(await app.PostAsync(AppKit.Prefix + circle + "/posts", form));
        var photo = (long)Assert.Single(post["photos"]!.AsArray())!["id"]!;
        var (inBrowser, inApp) = ($"/api/app/photos/{photo}", $"{AppKit.Prefix}photos/{photo}");

        var shown = await anna.GetAsync(inBrowser);
        var tag = shown.Headers.ETag!;
        foreach (var answer in new[] { shown, await app.GetAsync(inApp) })
        {
            Assert.Equal((HttpStatusCode.OK, true, true), (answer.StatusCode, answer.Headers.CacheControl!.Private, answer.Headers.CacheControl.NoCache));
            Assert.Null(answer.Headers.CacheControl.MaxAge);
            Assert.Equal(tag, answer.Headers.ETag);
        }

        async Task<HttpStatusCode> AgainAsync(Func<HttpRequestMessage, Task<HttpResponseMessage>> send, string path)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.IfNoneMatch.Add(tag);
            return (await send(request)).StatusCode;
        }

        Assert.Equal(HttpStatusCode.NotModified, await AgainAsync(anna.SendAsync, inBrowser));
        Assert.Equal(HttpStatusCode.NotModified, await AgainAsync(app.SendAsync, inApp));

        var (_, eve) = await kit.PersonAsync($"eve-{Guid.NewGuid():N}@example.com", "Eve");
        var evesApp = kit.Client(await kit.TokenAsync(eve, "matfamily-ios", "iPhone"));
        Assert.Equal(HttpStatusCode.NotFound, await AgainAsync(eve.SendAsync, inBrowser));
        Assert.Equal(HttpStatusCode.NotFound, await AgainAsync(evesApp.SendAsync, inApp));
        Assert.NotEqual(HttpStatusCode.NotModified, await AgainAsync(new Browser(kit.Site).SendAsync, inBrowser));

        await SendAsync(app, HttpMethod.Delete, $"{circle}/posts/{(long)post["id"]!}", expected: HttpStatusCode.NoContent);
        Assert.Equal(HttpStatusCode.NotFound, await AgainAsync(anna.SendAsync, inBrowser));
        Assert.Equal(HttpStatusCode.NotFound, await AgainAsync(app.SendAsync, inApp));
    }

    [DbFact]
    public async Task An_invitation_brings_a_person_in_as_the_member_it_is_for()
    {
        var (app, circle, me) = await FamilyAsync("Greta");
        var leo = await SendAsync(app, HttpMethod.Post, circle + "/members", new { name = "Leo", color = "#0f7a80", role = "child", birthday = "2015-07-22" }, HttpStatusCode.Created);
        var invite = await SendAsync(app, HttpMethod.Post, circle + "/invites", new { role = "child", memberId = (long)leo["id"]! }, HttpStatusCode.Created);
        var token = ((string)invite["url"]!).Split('/')[^1];
        var (guest, own, _) = await FamilyAsync("Leo");
        Assert.Equal("Familie Greta", (string)(await GetAsync(guest, "invites/" + token))["circleName"]!);
        await SendAsync(guest, HttpMethod.Post, $"invites/{token}/join", new { });
        await SendAsync(guest, HttpMethod.Get, "invites/" + token, expected: HttpStatusCode.NotFound);
        Assert.Equal(2, (await GetAsync(guest, "me"))["circles"]!.AsArray().Count);
        var members = (await GetAsync(guest, circle))["members"]!.AsArray();
        Assert.Equal(2, members.Count);
        Assert.True((bool)members.Single(m => (string)m!["name"]! == "Leo")!["isMe"]!);

        // a child does not run the circle
        await SendAsync(guest, HttpMethod.Delete, $"{circle}/members/{me}", expected: HttpStatusCode.Forbidden);
        await SendAsync(guest, HttpMethod.Delete, circle, expected: HttpStatusCode.Forbidden);
        await SendAsync(guest, HttpMethod.Post, own + "/select", new { }, HttpStatusCode.NoContent);
        Assert.Equal(own, "circles/" + (long)(await GetAsync(guest, "me"))["current"]!);

        var feed = await SendAsync(app, HttpMethod.Post, circle + "/feed", new { });
        var calendar = await kit.Client().GetAsync(new Uri((string)feed["url"]!).AbsolutePath);
        Assert.Equal("text/calendar", calendar.Content.Headers.ContentType!.MediaType);
        await SendAsync(app, HttpMethod.Delete, circle + "/feed", expected: HttpStatusCode.NoContent);
        Assert.Equal(HttpStatusCode.NotFound, (await kit.Client().GetAsync(new Uri((string)feed["url"]!).AbsolutePath)).StatusCode);
    }

    [DbFact]
    public async Task A_device_that_signs_out_has_no_token_any_more()
    {
        var (app, _, _) = await FamilyAsync("Hanna");
        await SendAsync(app, HttpMethod.Post, "device/logout", expected: HttpStatusCode.NoContent);
        await SendAsync(app, HttpMethod.Get, "me", expected: HttpStatusCode.Unauthorized);
        await SendAsync(kit.Client(), HttpMethod.Post, "device/logout", expected: HttpStatusCode.Unauthorized);
    }
}
