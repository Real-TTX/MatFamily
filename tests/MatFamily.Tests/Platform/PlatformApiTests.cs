using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using MatFamily.Data;
using MatFamily.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MatFamily.Tests.Platform;

/// <summary>The platform contract of MatDesign docs/PLATFORM.md as MatFamily answers it: shapes, status codes, access (the whole app, PostgreSQL).</summary>
public sealed class PlatformApiTests(MatFamilyFactory site) : IClassFixture<MatFamilyFactory>
{
    private static readonly string[] Protected = ["/api/state", "/api/state/openItems", "/api/configure"];

    [DbFact]
    public async Task Health_answers_without_a_key()
    {
        var response = await site.CreateClient().GetAsync("/api/health");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        Assert.Equal("ok", doc.RootElement.GetProperty("status").GetString());
        Assert.Equal("matfamily", doc.RootElement.GetProperty("app").GetString());
        Assert.False(string.IsNullOrEmpty(doc.RootElement.GetProperty("version").GetString()));
        Assert.Contains(doc.RootElement.GetProperty("checks").EnumerateArray(),
            c => c.GetProperty("name").GetString() == "database" && c.GetProperty("status").GetString() == "ok");

        // The old address stays for whoever watches it.
        Assert.Equal(HttpStatusCode.OK, (await site.CreateClient().GetAsync("/health")).StatusCode);
    }

    [DbFact]
    public async Task The_served_definition_is_valid_has_an_etag_and_no_secret()
    {
        var client = site.CreateClient();
        var response = await client.GetAsync("/api");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        var text = await response.Content.ReadAsStringAsync();
        Assert.Empty(MatPlatform.MatPlatformValidator.Validate(text, MatPlatform.MatPlatformValidator.ReadSprite(Repo.Sprite)));

        using var request = new HttpRequestMessage(HttpMethod.Get, "/api");
        request.Headers.TryAddWithoutValidation("If-None-Match", response.Headers.ETag!.Tag);
        Assert.Equal(HttpStatusCode.NotModified, (await client.SendAsync(request)).StatusCode);

        using var doc = JsonDocument.Parse(text);
        var root = doc.RootElement;
        Assert.Equal(2, root.GetProperty("contract").GetInt32());
        Assert.Equal("family", root.GetProperty("contributes").GetProperty("launchers")[0].GetProperty("id").GetString());
        Assert.Equal("matfamily", root.GetProperty("app").GetProperty("id").GetString());
        Assert.Equal("#b0506e", root.GetProperty("app").GetProperty("accent").GetString());
        Assert.True(root.GetProperty("auth").GetProperty("apiKey").GetBoolean());
        Assert.False(root.GetProperty("auth").TryGetProperty("identity", out _));

        // Never the key, a user, the database or a path of the host.
        Assert.DoesNotContain(MatFamilyFactory.ApiKey, text);
        Assert.DoesNotContain(MatFamilyFactory.AdminEmail, text);
        Assert.DoesNotContain("matfamily_t_", text);
    }

    [DbFact]
    public async Task The_definition_follows_accept_language()
    {
        var client = site.CreateClient();
        using var german = new HttpRequestMessage(HttpMethod.Get, "/api");
        german.Headers.TryAddWithoutValidation("Accept-Language", "de-DE");
        using var english = new HttpRequestMessage(HttpMethod.Get, "/api");
        english.Headers.TryAddWithoutValidation("Accept-Language", "en-US,en;q=0.9");

        using var de = JsonDocument.Parse(await (await client.SendAsync(german)).Content.ReadAsStringAsync());
        using var en = JsonDocument.Parse(await (await client.SendAsync(english)).Content.ReadAsStringAsync());
        Assert.Equal("Übersicht", de.RootElement.GetProperty("pages")[0].GetProperty("label").GetString());
        Assert.Equal("Overview", en.RootElement.GetProperty("pages")[0].GetProperty("label").GetString());
    }

    [DbFact]
    public async Task State_configure_and_actions_need_the_key()
    {
        var anonymous = site.CreateClient();
        foreach (var path in Protected)
        {
            var response = await anonymous.GetAsync(path);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
            Assert.Equal("application/json", response.Content.Headers.ContentType?.MediaType);
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PutAsJsonAsync("/api/configure", new { values = new { registrationOpen = false } })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await anonymous.PostAsync("/api/actions/cleanUp", null)).StatusCode);

        var wrong = site.CreateClient();
        wrong.DefaultRequestHeaders.Add("X-Api-Key", "wrong");
        Assert.Equal(HttpStatusCode.Unauthorized, (await wrong.GetAsync("/api/state")).StatusCode);

        // A bearer token is no way in while MatIdentity is not configured.
        var bearer = site.CreateClient();
        bearer.DefaultRequestHeaders.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", "abc.def.ghi");
        Assert.Equal(HttpStatusCode.Unauthorized, (await bearer.GetAsync("/api/state")).StatusCode);
    }

    [DbFact]
    public async Task State_answers_every_tile_with_the_real_numbers_and_one_value_by_key()
    {
        await AddSampleDataAsync();

        var api = site.Api();
        using var definition = JsonDocument.Parse(await api.GetStringAsync("/api"));
        var text = await api.GetStringAsync("/api/state");
        using var state = JsonDocument.Parse(text);
        var values = state.RootElement.GetProperty("values");
        Assert.True(state.RootElement.TryGetProperty("time", out _));

        foreach (var key in definition.RootElement.GetProperty("state").EnumerateArray().Select(s => s.GetProperty("key").GetString()!))
        {
            Assert.True(values.TryGetProperty(key, out var value), $"No value for {key}");
            Assert.True(value.TryGetProperty("value", out _), $"{key} has no value field");
        }

        long Number(string key) => values.GetProperty(key).GetProperty("value").GetInt64();

        // the administrator and one more active person; one circle with two members (a third one was removed); an event (another one is deleted), two open entries, a post, a device
        Assert.Equal(2, Number("users"));
        Assert.Equal(1, Number("circles"));
        Assert.Equal(2, Number("members"));
        Assert.Equal(1, Number("events"));
        Assert.Equal(2, Number("openItems"));
        Assert.Equal(1, Number("posts"));
        Assert.Equal(1, Number("pushDevices"));
        // the tile of the registration says what is saved: open (info) or closed (ok, the default)
        using (var settings = site.Services.CreateScope())
        {
            var open = (await settings.ServiceProvider.GetRequiredService<InstanceService>().SettingsAsync()).RegistrationOpen;
            Assert.Equal(open ? "info" : "ok", values.GetProperty("registration").GetProperty("value").GetString());
        }
        Assert.Equal(JsonValueKind.String, values.GetProperty("lastActivity").GetProperty("value").ValueKind);

        // No secret of the sample data: no key of a device, no key of an invitation.
        Assert.DoesNotContain("device-secret", text);

        var one = await api.GetAsync("/api/state/openItems");
        Assert.Equal(HttpStatusCode.OK, one.StatusCode);
        using (var doc = JsonDocument.Parse(await one.Content.ReadAsStringAsync()))
        {
            Assert.Equal("openItems", doc.RootElement.GetProperty("key").GetString());
            Assert.Equal(2, doc.RootElement.GetProperty("value").GetInt32());
        }

        Assert.Equal(HttpStatusCode.NotFound, (await api.GetAsync("/api/state/nothing")).StatusCode);
    }

    [DbFact]
    public async Task Configure_answers_every_field_and_saves_a_change_where_the_admin_page_reads_it()
    {
        var api = site.Api();
        using var definition = JsonDocument.Parse(await api.GetStringAsync("/api"));
        using (var configuration = JsonDocument.Parse(await api.GetStringAsync("/api/configure")))
        {
            var values = configuration.RootElement.GetProperty("values");
            foreach (var field in definition.RootElement.GetProperty("configure").EnumerateArray())
            {
                Assert.True(values.TryGetProperty(field.GetProperty("key").GetString()!, out _));
            }
        }

        var saved = await api.PutAsJsonAsync("/api/configure", new { values = new { registrationOpen = false, publicUrl = "https://family.example.com/" } });
        Assert.Equal(HttpStatusCode.OK, saved.StatusCode);
        using (var doc = JsonDocument.Parse(await saved.Content.ReadAsStringAsync()))
        {
            var values = doc.RootElement.GetProperty("values");
            Assert.False(values.GetProperty("registrationOpen").GetBoolean());
            Assert.Equal("https://family.example.com", values.GetProperty("publicUrl").GetString());
        }

        using (var scope = site.Services.CreateScope())
        {
            var (open, url) = await scope.ServiceProvider.GetRequiredService<InstanceService>().SettingsAsync();
            Assert.False(open);
            Assert.Equal("https://family.example.com", url);
        }

        // Only the keys that change; an empty address clears it.
        Assert.Equal(HttpStatusCode.OK, (await api.PutAsJsonAsync("/api/configure", new { values = new { publicUrl = "" } })).StatusCode);
        using (var scope = site.Services.CreateScope())
        {
            var (open, url) = await scope.ServiceProvider.GetRequiredService<InstanceService>().SettingsAsync();
            Assert.False(open);
            Assert.Null(url);
        }

        Assert.Equal(HttpStatusCode.OK, (await api.PutAsJsonAsync("/api/configure", new { values = new { registrationOpen = true } })).StatusCode);
    }

    [DbFact]
    public async Task A_wrong_value_or_an_unknown_key_is_400_and_saves_nothing()
    {
        bool before;
        using (var first = site.Services.CreateScope())
        {
            before = (await first.ServiceProvider.GetRequiredService<InstanceService>().SettingsAsync()).RegistrationOpen;
        }

        var api = site.Api();
        var wrong = await api.PutAsJsonAsync("/api/configure", new { values = new { registrationOpen = !before, publicUrl = "ftp://files.example.com" } });
        Assert.Equal(HttpStatusCode.BadRequest, wrong.StatusCode);
        using (var doc = JsonDocument.Parse(await wrong.Content.ReadAsStringAsync()))
        {
            Assert.True(doc.RootElement.GetProperty("errors").TryGetProperty("publicUrl", out _));
        }

        var unknown = await api.PutAsJsonAsync("/api/configure", new { values = new { registrationOpen = !before, vapidPrivateKey = "x" } });
        Assert.Equal(HttpStatusCode.BadRequest, unknown.StatusCode);

        var typed = await api.PutAsJsonAsync("/api/configure", new { values = new { registrationOpen = "no" } });
        Assert.Equal(HttpStatusCode.BadRequest, typed.StatusCode);

        using var scope = site.Services.CreateScope();
        Assert.Equal(before, (await scope.ServiceProvider.GetRequiredService<InstanceService>().SettingsAsync()).RegistrationOpen);
    }

    [DbFact]
    public async Task The_clean_up_runs_and_an_unknown_or_link_action_is_404()
    {
        var api = site.Api();
        var response = await api.PostAsync("/api/actions/cleanUp", null);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        using (var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync()))
        {
            Assert.True(doc.RootElement.GetProperty("ok").GetBoolean());
            Assert.False(string.IsNullOrEmpty(doc.RootElement.GetProperty("message").GetString()));
        }

        Assert.Equal(HttpStatusCode.NotFound, (await api.PostAsync("/api/actions/nothing", null)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await api.PostAsync("/api/actions/openApp", null)).StatusCode);
    }

    [DbFact]
    public async Task The_apis_of_the_app_answer_their_own_way()
    {
        Assert.Equal(HttpStatusCode.NotFound, (await site.CreateClient().GetAsync("/calendar/feed/" + Guid.NewGuid() + ".ics")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await site.Api().GetAsync("/api/apps/v1/me")).StatusCode);
    }

    private async Task AddSampleDataAsync()
    {
        using var scope = site.Services.CreateScope();
        var accounts = scope.ServiceProvider.GetRequiredService<AccountService>();
        var users = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var db = scope.ServiceProvider.GetRequiredService<MatFamilyDb>();
        var admin = await users.Users.SingleAsync(u => u.Email == MatFamilyFactory.AdminEmail);
        var (other, _) = await accounts.RegisterAsync("someone@example.com", "Someone", "Secret-Passw0rd-1");
        var (inactive, _) = await accounts.RegisterAsync("gone@example.com", "Gone", "Secret-Passw0rd-2");
        inactive!.IsActive = false;
        await users.SaveChangesAsync();

        _ = other;
        var circle = new Circle { Name = "Home" };
        db.Circles.Add(circle);
        await db.SaveChangesAsync();
        var anna = new Member { CircleId = circle.Id, PersonId = admin.Id, Name = "Anna", Role = MemberRole.Admin };
        db.Members.AddRange(anna, new Member { CircleId = circle.Id, Name = "Ben", Role = MemberRole.Child }, new Member { CircleId = circle.Id, Name = "Gone", UpdateState = SoftEntity.Deleted });
        var list = new FamilyList { CircleId = circle.Id, Name = "Shopping" };
        db.Lists.Add(list);
        await db.SaveChangesAsync();
        var today = DateOnly.FromDateTime(DateTime.Now);
        db.Events.AddRange(
            new CalendarEvent { CircleId = circle.Id, Title = "Dentist", StartDate = today, EndDate = today },
            new CalendarEvent { CircleId = circle.Id, Title = "Deleted", StartDate = today, EndDate = today, UpdateState = SoftEntity.Deleted });
        db.Items.AddRange(
            new ListItem { CircleId = circle.Id, ListId = list.Id, Text = "Milk" },
            new ListItem { CircleId = circle.Id, ListId = list.Id, Text = "Bread" },
            new ListItem { CircleId = circle.Id, ListId = list.Id, Text = "Done", IsDone = true });
        db.Posts.Add(new Post { CircleId = circle.Id, AuthorId = anna.Id, Text = "Hello" });
        db.PushDevices.Add(new PushDevice { UserId = admin.Id, Endpoint = "https://fcm.googleapis.com/fcm/send/x", P256dh = "key", Auth = "device-secret", Name = "Test" });
        await db.SaveChangesAsync();
    }
}

/// <summary>Without <c>MAT_API_KEY</c> nobody gets in with a key, while <c>/api</c> and <c>/api/health</c> still answer.</summary>
public sealed class PlatformWithoutKeyTests(NoKeyFactory site) : IClassFixture<NoKeyFactory>
{
    [DbFact]
    public async Task Without_a_key_the_protected_endpoints_are_401_and_the_definition_says_so()
    {
        var client = site.CreateClient();
        client.DefaultRequestHeaders.Add("X-Api-Key", MatFamilyFactory.ApiKey);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/state")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/configure")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/connections")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/health")).StatusCode);

        using var doc = JsonDocument.Parse(await client.GetStringAsync("/api"));
        Assert.False(doc.RootElement.GetProperty("auth").GetProperty("apiKey").GetBoolean());
    }
}

/// <summary>MatFamily with <c>MAT_PUBLIC_URL</c>: the address in force everywhere, fixed in the definition, on the admin page and in the platform API.</summary>
public sealed class PlatformPublicUrlTests(PublicUrlFactory site) : IClassFixture<PublicUrlFactory>
{
    [DbFact]
    public async Task MAT_PUBLIC_URL_is_the_address_and_cannot_be_changed()
    {
        var api = site.Api();
        using (var doc = JsonDocument.Parse(await api.GetStringAsync("/api")))
        {
            var field = doc.RootElement.GetProperty("configure").EnumerateArray().Single(f => f.GetProperty("key").GetString() == "publicUrl");
            Assert.True(field.GetProperty("fixed").GetBoolean());
        }

        using (var doc = JsonDocument.Parse(await api.GetStringAsync("/api/configure")))
        {
            Assert.Equal(PublicUrlFactory.PublicUrl, doc.RootElement.GetProperty("values").GetProperty("publicUrl").GetString());
        }

        var refused = await api.PutAsJsonAsync("/api/configure", new { values = new { publicUrl = "https://other.example.com" } });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);

        // the admin page shows it read-only; a post leaves it as it is and keeps the stored value apart
        var admin = new Browser(site);
        Assert.Equal(HttpStatusCode.Redirect, (await admin.SignInAsync("/Account/Login", MatFamilyFactory.AdminEmail, MatFamilyFactory.AdminPassword)).StatusCode);
        var html = await (await admin.GetAsync("/Admin/System")).Content.ReadAsStringAsync();
        Assert.Contains("value=\"" + PublicUrlFactory.PublicUrl + "\"", html);
        Assert.Contains("MAT_PUBLIC_URL", html);
        var saved = await admin.PostAsync("/Admin/System", new Dictionary<string, string>
        {
            ["__RequestVerificationToken"] = Browser.Antiforgery(html),
            ["RegistrationOpen"] = "false",
            ["PublicUrl"] = "https://other.example.com",
        });
        Assert.Equal(HttpStatusCode.Redirect, saved.StatusCode);
        using var scope = site.Services.CreateScope();
        Assert.Equal(PublicUrlFactory.PublicUrl, (await scope.ServiceProvider.GetRequiredService<InstanceService>().SettingsAsync()).PublicUrl);
        Assert.Null((await scope.ServiceProvider.GetRequiredService<AccountService>().SettingsAsync()).PublicUrl);
    }
}

/// <summary>The Connections area of MatFamily (MatPlatform's <c>&lt;mat-connections /&gt;</c>): for administrators only, it says what MatFamily uses and adds to a home screen.</summary>
public sealed class ConnectionsTests(MatFamilyFactory site) : IClassFixture<MatFamilyFactory>
{
    [DbFact]
    public async Task The_Connections_area_is_for_administrators_and_says_what_MatFamily_uses()
    {
        var api = site.Api();
        using (var doc = JsonDocument.Parse(await api.GetStringAsync("/api/connections")))
        {
            var use = Assert.Single(doc.RootElement.GetProperty("uses").EnumerateArray());
            Assert.Equal(("identity.oidc", "none"), (use.GetProperty("capability").GetString(), use.GetProperty("source").GetString()));
            Assert.Empty(doc.RootElement.GetProperty("offers").EnumerateArray());
            Assert.Equal("family", doc.RootElement.GetProperty("contributes").GetProperty("launchers")[0].GetProperty("id").GetString());
        }

        var admin = new Browser(site);
        Assert.Equal(HttpStatusCode.Redirect, (await admin.SignInAsync("/Account/Login", MatFamilyFactory.AdminEmail, MatFamilyFactory.AdminPassword)).StatusCode);
        var page = await admin.GetAsync("/Admin/Connections");
        Assert.Equal(HttpStatusCode.OK, page.StatusCode);
        var html = await page.Content.ReadAsStringAsync();
        Assert.Contains("data-connections", html);
        Assert.Contains("href=\"/Admin/Connections\"", html);

        // a person who is not an administrator gets neither the page nor the menu entry
        var name = "u" + Guid.NewGuid().ToString("N")[..10];
        using (var scope = site.Services.CreateScope())
        {
            var (user, error) = await scope.ServiceProvider.GetRequiredService<AccountService>().RegisterAsync(name + "@example.com", name, "Correct-Horse-Battery");
            Assert.True(user is not null, error?.Message);
        }

        var person = new Browser(site);
        Assert.Equal(HttpStatusCode.Redirect, (await person.SignInAsync("/Account/Login", name + "@example.com", "Correct-Horse-Battery")).StatusCode);
        Assert.NotEqual(HttpStatusCode.OK, (await person.GetAsync("/Admin/Connections")).StatusCode);
        Assert.DoesNotContain("href=\"/Admin/Connections\"", await (await person.GetAsync("/Account")).Content.ReadAsStringAsync());
    }
}
