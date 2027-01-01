using System.Globalization;
using System.Text.Json;
using MatFamily.Data;
using MatFamily.Domain.Calendar;
using MatFamily.Domain.Shopping;
using MatFamily.Hosting;
using MatFamily.Localization;
using MatFamily.Services;
using MatFamily.Services.Apps;
using MatFamily.Services.Notifications;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http.Features;

namespace MatFamily.Api;

/// <summary>
/// The API for apps, <c>/api/apps/v1</c> (docs/APP-API.md, <see cref="FamilyAddresses.AppApi"/>): MatFamily on an iPhone and on a computer. How a device signs in is the
/// host's (the standalone MatFamily: <c>device/start</c>, <c>device/poll</c> and its tokens): the host guards the group, every call runs as the person of the device's
/// <see cref="FamilyActor"/> – the cookie of the browser is never accepted here.
/// Errors are JSON <c>{ "error", "message", "field"? }</c> in the person's language: 401 for a token that does not work (any more), 404 for what the person may not see
/// (never 403 for that), 403 for what their role may not do, 422 with the field for a value that does not fit, 429 for too many calls.
/// The endpoints only read the request and call the same services as the pages.
/// </summary>
public static class AppsApi
{
    /// <summary>The rate limit of the calls: per token.</summary>
    public const string CallPolicy = "matfamily-apps";

    /// <summary>The photos of a post in one request.</summary>
    public const long MaxUpload = 60L * 1024 * 1024;

    /// <summary>camelCase, every property written (also null).</summary>
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private const int MaxBody = 1024 * 1024;

    /// <summary>The group of the API for apps: JSON of its own, no anti-forgery, nothing cached. A host maps the sign-in of its devices into it.</summary>
    public static RouteGroupBuilder AppsGroup(this IEndpointRouteBuilder routes)
        => routes.MapGroup(routes.ServiceProvider.GetRequiredService<FamilyAddresses>().AppApi).DisableAntiforgery().AddEndpointFilter(PlainAsync);

    /// <summary>Maps the calls into <paramref name="api"/> (<see cref="AppsGroup"/>); <paramref name="guard"/> is the host's: it lets only a signed-in device through.</summary>
    public static void MapAppsApi(this RouteGroupBuilder api, Func<RouteGroupBuilder, RouteGroupBuilder> guard)
    {
        var my = guard(api.MapGroup(string.Empty)).RequireRateLimiting(CallPolicy).AddEndpointFilter(LanguageAsync);

        // ---- the person and their circles ---------------------------------------------------------------------------------------------------------
        my.MapGet("me", async (CurrentPerson me, PeopleService people, CircleService circles, CancellationToken ct) =>
        {
            var person = await people.FindAsync(me.RequiredId, ct);
            var current = await circles.ContextAsync(ct: ct);
            return Ok(new
            {
                person = new PersonRecord(me.RequiredId, me.DisplayName, person?.Email ?? string.Empty, Languages.Current, me.TimeZone),
                circles = (await circles.ListAsync(ct)).Select(Records.Of),
                current = current?.CircleId,
                colors = Palette.Colors,
                aisles = Aisles.InOrder.Select(a => new AisleRecord((int)a, FamilyText.AisleName(a))),
                features = new[] { "circles", "calendar", "lists", "recipes", "meals", "board", "live" },
            });
        });
        my.MapGet("live", (HttpContext http, CurrentPerson me) => LiveStream.RunAsync(http, me.RequiredId, me.AppDeviceTab!));
        my.MapGet("photos/{id:long}", async (long id, HttpContext http, CurrentPerson me, PhotoService photos) => await FamilyApi.PhotoAsync(http, photos, me.RequiredId, id) ?? Fail(ApiFailure.NotFound()));

        my.MapPost("circles", (HttpContext http, CircleService circles) => WithBodyAsync(http, async b =>
        {
            var made = await circles.CreateAsync(b.Text("name"), b.Text("color"), http.RequestAborted);
            return made.Ok ? Ok(Records.Of((await circles.ContextAsync(made.Value!.Id))!), StatusCodes.Status201Created) : Fail(made.Problem!);
        }));

        // an invitation: what it is for, and yes
        my.MapGet("invites/{token:guid}", async (Guid token, CircleService circles, CancellationToken ct) => await circles.LookAsync(token, ct) is { } invite ? Ok(invite) : Fail(ApiFailure.NotFound()));
        my.MapPost("invites/{token:guid}/join", async (Guid token, CircleService circles, CancellationToken ct) =>
        {
            var joined = await circles.JoinAsync(token, ct);
            return joined.Ok ? Ok(Records.Of((await circles.ContextAsync(joined.Value, ct))!)) : Fail(joined.Problem!);
        });

        // ---- everything else is in a circle the person is a member of -------------------------------------------------------------------------------
        var circle = my.MapGroup("circles/{circleId:long}").AddEndpointFilter(CircleAsync);
        circle.MapGet(string.Empty, (HttpContext http) => Ok(Records.Of(Family(http))));
        circle.MapPut(string.Empty, (HttpContext http, CircleService circles) => WithBodyAsync(http, async b =>
        {
            var saved = await circles.UpdateAsync(Family(http), b.Text("name"), b.Text("color"), http.RequestAborted);
            return saved.Ok ? Ok(Records.Of(Family(http))) : Fail(saved.Problem!);
        }));
        circle.MapDelete(string.Empty, async (HttpContext http, CircleService circles) => Done(await circles.DeleteAsync(Family(http), http.RequestAborted)));
        circle.MapPost("select", async (HttpContext http, CircleService circles) => await circles.SwitchAsync(Family(http).CircleId, http.RequestAborted) ? Results.NoContent() : Fail(ApiFailure.NotFound()));
        circle.MapGet("home", async (HttpContext http, HomeService home, CurrentPerson me) => Ok(Records.Of(Family(http), await home.GetAsync(Family(http), me.Today, http.RequestAborted))));

        MapMembers(circle);
        MapCalendar(circle);
        MapLists(circle);
        MapKitchen(circle);
        MapBoard(circle);

        // a path or a method this server does not know: without it the host's fallback policy answers 401, and an app newer than the server would ask to sign in again
        my.MapFallback("{**path}", () => Fail(ApiFailure.NotFound()));
    }

    private static void MapMembers(RouteGroupBuilder circle)
    {
        MemberInput Input(ApiBody b) => new(b.Text("name"), b.Text("color"), Choice<MemberRole>(b, "role") ?? MemberRole.Child, b.Date("birthday"));

        circle.MapPost("members", (HttpContext http, CircleService circles) => WithBodyAsync(http, async b =>
            Answer(await circles.AddMemberAsync(Family(http), Input(b), http.RequestAborted), m => Records.Of(Family(http), m), StatusCodes.Status201Created)));
        circle.MapPut("members/{id:long}", (long id, HttpContext http, CircleService circles) => WithBodyAsync(http, async b =>
        {
            var input = Input(b);
            if (!b.Has("role") && Family(http).Member(id) is { } member)
            {
                input = input with { Role = member.Role };
            }

            return Answer(await circles.UpdateMemberAsync(Family(http), id, input, http.RequestAborted), m => Records.Of(Family(http), m));
        }));
        circle.MapDelete("members/{id:long}", async (long id, HttpContext http, CircleService circles) => Done(await circles.RemoveMemberAsync(Family(http), id, http.RequestAborted)));

        circle.MapGet("invites", async (HttpContext http, CircleService circles, IFamilyHost host, LinkGenerator links) =>
        {
            var root = await RootAsync(http, host);
            return Ok((await circles.InvitesAsync(Family(http), http.RequestAborted)).Select(i => Invitation(i, root, links)));
        });
        circle.MapPost("invites", (HttpContext http, CircleService circles, IFamilyHost host, LinkGenerator links) => WithBodyAsync(http, async b =>
        {
            var invite = await circles.InviteAsync(Family(http), Choice<MemberRole>(b, "role") ?? MemberRole.Adult, b.Id("memberId"), http.RequestAborted);
            var root = await RootAsync(http, host);
            return Answer(invite, i => Invitation(i, root, links), StatusCodes.Status201Created);
        }));
        circle.MapDelete("invites/{id:long}", async (long id, HttpContext http, CircleService circles) => Done(await circles.RevokeAsync(Family(http), id, http.RequestAborted)));

        circle.MapPost("feed", (HttpContext http, CircleService circles, IFamilyHost host, FamilyAddresses where) => WithBodyAsync(http, async b =>
            Ok(new { url = await RootAsync(http, host) + where.Feed + "/" + await circles.FeedTokenAsync(Family(http), b.Bool("renew") == true, http.RequestAborted) + ".ics" })));
        circle.MapDelete("feed", async (HttpContext http, CircleService circles) =>
        {
            await circles.EndFeedAsync(Family(http), http.RequestAborted);
            return Results.NoContent();
        });
    }

    private static void MapCalendar(RouteGroupBuilder circle)
    {
        EventInput Input(ApiBody b) => new(b.Text("title"), b.Date("start") ?? throw new ApiBodyException("start"), b.Time("startTime"), b.Date("end"), b.Time("endTime"), b.Text("location"), b.Text("notes"),
            Rule(b), b.Bool("isPrivate") == true, b.Int("reminder"), b.Ids("members") ?? []);

        circle.MapGet("events", async (string? from, string? to, long? member, HttpContext http, CalendarService calendar, CurrentPerson me) =>
        {
            var first = Query(from, "from") ?? me.Today;
            var last = Query(to, "to") ?? first.AddDays(31);
            return Ok((await calendar.BetweenAsync(Family(http), first, last, member, http.RequestAborted)).Select(Records.Of));
        });
        circle.MapGet("events/{id:long}", async (long id, HttpContext http, CalendarService calendar) =>
            await calendar.FindAsync(Family(http), id, http.RequestAborted) is { } e ? Ok(Records.Of(Family(http), e)) : Fail(ApiFailure.NotFound()));
        circle.MapPost("events", (HttpContext http, CalendarService calendar) => WithBodyAsync(http, async b =>
            Answer(await calendar.CreateAsync(Family(http), Input(b), http.RequestAborted), e => Records.Of(Family(http), e), StatusCodes.Status201Created)));

        // date: the time of the series that was opened; scope: one, following, all
        circle.MapPut("events/{id:long}", (long id, HttpContext http, CalendarService calendar) => WithBodyAsync(http, async b =>
            Answer(await calendar.UpdateAsync(Family(http), id, b.Date("date"), Choice<SeriesScope>(b, "scope") ?? SeriesScope.All, Input(b), http.RequestAborted), e => Records.Of(Family(http), e))));
        circle.MapDelete("events/{id:long}", async (long id, string? date, string? scope, HttpContext http, CalendarService calendar) =>
            Done(await calendar.DeleteAsync(Family(http), id, Query(date, "date"), string.IsNullOrEmpty(scope) ? SeriesScope.All : Records.Parse<SeriesScope>(scope) ?? throw new ApiBodyException("scope"), http.RequestAborted)));
    }

    private static void MapLists(RouteGroupBuilder circle)
    {
        circle.MapGet("lists", async (HttpContext http, ListService lists) => Ok((await lists.ListsAsync(Family(http), http.RequestAborted)).Select(Records.Of)));
        circle.MapGet("lists/{id:long}", async (long id, HttpContext http, ListService lists) => await ListAsync(id, http, lists));
        circle.MapPost("lists", (HttpContext http, ListService lists) => WithBodyAsync(http, async b =>
        {
            var saved = await lists.SaveListAsync(Family(http), null, b.Text("name"), Choice<ListKind>(b, "kind") ?? ListKind.Other, b.Text("color"), http.RequestAborted);
            return saved.Ok ? await ListAsync(saved.Value!.Id, http, lists, StatusCodes.Status201Created) : Fail(saved.Problem!);
        }));
        circle.MapPut("lists/{id:long}", (long id, HttpContext http, ListService lists) => WithBodyAsync(http, async b =>
        {
            var saved = await lists.SaveListAsync(Family(http), id, b.Text("name"), Choice<ListKind>(b, "kind") ?? ListKind.Other, b.Text("color"), http.RequestAborted);
            return saved.Ok ? await ListAsync(id, http, lists) : Fail(saved.Problem!);
        }));
        circle.MapDelete("lists/{id:long}", async (long id, HttpContext http, ListService lists) => Done(await lists.DeleteListAsync(Family(http), id, http.RequestAborted)));

        // what was typed, one entry per line; answers the whole list (an entry may have been raised instead of added)
        circle.MapPost("lists/{id:long}/items", (long id, HttpContext http, ListService lists) => WithBodyAsync(http, async b =>
        {
            var added = await lists.AddAsync(Family(http), id, b.Text("text"), http.RequestAborted);
            return added.Ok ? await ListAsync(id, http, lists, StatusCodes.Status201Created, [.. added.Value!.Select(i => i.Id)]) : Fail(added.Problem!);
        }));
        circle.MapPost("lists/{id:long}/clear", async (long id, HttpContext http, ListService lists) =>
        {
            var cleared = await lists.ClearDoneAsync(Family(http), id, http.RequestAborted);
            return cleared.Ok ? await ListAsync(id, http, lists) : Fail(cleared.Problem!);
        });

        circle.MapGet("tasks", async (string? to, bool? mine, HttpContext http, ListService lists, CurrentPerson me) =>
            Ok((await lists.DueAsync(Family(http), Query(to, "to") ?? me.Today, mine == true ? Family(http).Me.Id : null, http.RequestAborted)).Select(Records.Of)));
        circle.MapPut("items/{id:long}", (long id, HttpContext http, ListService lists) => WithBodyAsync(http, async b =>
            Answer(await lists.UpdateItemAsync(Family(http), id, new ItemInput(b.Text("text"), b.Text("quantity"), (Aisle?)b.Int("aisle") is { } a ? Enum.IsDefined(a) ? a : throw new ApiBodyException("aisle") : null,
                b.Text("notes"), b.Id("assignee"), b.Date("due"), b.Time("dueTime"), Rule(b)), http.RequestAborted), Records.Of)));
        circle.MapPost("items/{id:long}/check", (long id, HttpContext http, ListService lists, CurrentPerson me) => WithBodyAsync(http, async b =>
            Answer(await lists.CheckAsync(Family(http), id, b.Bool("done") ?? true, me.Today, http.RequestAborted), Records.Of)));
        circle.MapDelete("items/{id:long}", async (long id, HttpContext http, ListService lists) => Done(await lists.DeleteItemAsync(Family(http), id, http.RequestAborted)));
    }

    private static void MapKitchen(RouteGroupBuilder circle)
    {
        circle.MapGet("recipes", async (string? q, HttpContext http, KitchenService kitchen) => Ok((await kitchen.RecipesAsync(Family(http), q, http.RequestAborted)).Select(Records.Of)));
        circle.MapGet("recipes/{id:long}", async (long id, int? servings, HttpContext http, KitchenService kitchen) =>
            await kitchen.FindAsync(Family(http), id, http.RequestAborted) is { } r ? Ok(Records.Detail(r, Math.Clamp(servings ?? r.Servings, 1, 100))) : Fail(ApiFailure.NotFound()));
        circle.MapPost("recipes", (HttpContext http, KitchenService kitchen) => SaveRecipeAsync(null, http, kitchen));
        circle.MapPut("recipes/{id:long}", (long id, HttpContext http, KitchenService kitchen) => SaveRecipeAsync(id, http, kitchen));
        circle.MapPost("recipes/{id:long}/favorite", (long id, HttpContext http, KitchenService kitchen) => WithBodyAsync(http, async b =>
            Answer(await kitchen.FavoriteAsync(Family(http), id, b.Bool("on") ?? true, http.RequestAborted), Records.Of)));
        circle.MapDelete("recipes/{id:long}", async (long id, HttpContext http, KitchenService kitchen) => Done(await kitchen.DeleteAsync(Family(http), id, http.RequestAborted)));

        // lines ("500 g flour") onto a shopping list; without listId the first one
        circle.MapPost("shop", (HttpContext http, KitchenService kitchen, ListService lists) => WithBodyAsync(http, async b =>
        {
            var done = await kitchen.ShopAsync(Family(http), b.Id("listId"), b.Texts("lines") ?? [], http.RequestAborted);
            return done.Ok ? await ListAsync(done.Value.List.Id, http, lists) : Fail(done.Problem!);
        }));

        MealInput Input(ApiBody b) => new(b.Date("date") ?? throw new ApiBodyException("date"), Choice<MealKind>(b, "kind") ?? MealKind.Dinner, b.Text("text"), b.Id("recipeId"));
        circle.MapGet("meals", async (string? from, string? to, HttpContext http, KitchenService kitchen, CurrentPerson me) =>
        {
            var first = Query(from, "from") ?? me.Today;
            return Ok((await kitchen.MealsAsync(Family(http), first, Query(to, "to") ?? first.AddDays(6), http.RequestAborted)).Select(Records.Of));
        });
        circle.MapGet("meals/needs", async (string? from, string? to, HttpContext http, KitchenService kitchen, CurrentPerson me) =>
        {
            var first = Query(from, "from") ?? me.Today;
            return Ok((await kitchen.NeedsAsync(Family(http), first, Query(to, "to") ?? first.AddDays(6), http.RequestAborted)).Select(KitchenService.Line));
        });
        circle.MapPost("meals", (HttpContext http, KitchenService kitchen) => WithBodyAsync(http, async b =>
            Answer(await kitchen.SaveMealAsync(Family(http), null, Input(b), http.RequestAborted), Records.Of, StatusCodes.Status201Created)));
        circle.MapPut("meals/{id:long}", (long id, HttpContext http, KitchenService kitchen) => WithBodyAsync(http, async b =>
            Answer(await kitchen.SaveMealAsync(Family(http), id, Input(b), http.RequestAborted), Records.Of)));
        circle.MapDelete("meals/{id:long}", async (long id, HttpContext http, KitchenService kitchen) => Done(await kitchen.DeleteMealAsync(Family(http), id, http.RequestAborted)));
    }

    /// <summary>A recipe as JSON, or as a form (multipart) with its photo in <c>photo</c>; <c>removePhoto</c> takes the photo away.</summary>
    private static Task<IResult> SaveRecipeAsync(long? id, HttpContext http, KitchenService kitchen) => WithBodyAsync(http, async b =>
    {
        var input = new RecipeInput(b.Text("name"), b.Text("ingredients"), b.Text("steps"), b.Int("servings") ?? 4, b.Int("minutes"), b.Text("source"), b.Bool("favorite") == true);
        var photo = (await PicturesAsync(http, "photo")).FirstOrDefault();
        return Answer(await kitchen.SaveAsync(Family(http), id, input, photo, b.Bool("removePhoto") == true, http.RequestAborted), Records.Detail, id is null ? StatusCodes.Status201Created : StatusCodes.Status200OK);
    });

    private static void MapBoard(RouteGroupBuilder circle)
    {
        circle.MapGet("posts", async (long? before, int? limit, HttpContext http, BoardService board) =>
        {
            var (posts, more) = await board.PageAsync(Family(http), before, limit ?? BoardService.PageSize, http.RequestAborted);
            return Ok(new { posts = posts.Select(p => Records.Of(Family(http), p)), more });
        });
        circle.MapGet("posts/{id:long}", (long id, HttpContext http, BoardService board) => PostAsync(id, http, board));

        // text, or a form (multipart) with text and the photos in photos
        circle.MapPost("posts", (HttpContext http, BoardService board, NotificationService news) => WithBodyAsync(http, async b =>
        {
            var added = await board.AddAsync(Family(http), b.Text("text"), await PicturesAsync(http, "photos"), http.RequestAborted);
            if (added.Ok)
            {
                _ = news.PostedAsync(added.Value!.CircleId, added.Value.Id);
            }

            return Answer(added, p => Records.Of(Family(http), p), StatusCodes.Status201Created);
        }));
        circle.MapDelete("posts/{id:long}", async (long id, HttpContext http, BoardService board) => Done(await board.DeleteAsync(Family(http), id, http.RequestAborted)));
        circle.MapPost("posts/{id:long}/like", (long id, HttpContext http, BoardService board) => WithBodyAsync(http, async b =>
        {
            var liked = await board.LikeAsync(Family(http), id, b.Bool("on") ?? true, http.RequestAborted);
            return liked.Ok ? await PostAsync(id, http, board) : Fail(liked.Problem!);
        }));
        circle.MapPost("posts/{id:long}/comments", (long id, HttpContext http, BoardService board, NotificationService news) => WithBodyAsync(http, async b =>
        {
            var added = await board.CommentAsync(Family(http), id, b.Text("text"), http.RequestAborted);
            if (!added.Ok)
            {
                return Fail(added.Problem!);
            }

            _ = news.CommentedAsync(added.Value!.CircleId, added.Value.Id);
            return await PostAsync(id, http, board, StatusCodes.Status201Created);
        }));
        circle.MapDelete("comments/{id:long}", async (long id, HttpContext http, BoardService board) => Done(await board.DeleteCommentAsync(Family(http), id, http.RequestAborted)));
    }

    // ---- the pieces of an answer ------------------------------------------------------------------------------------------------------------------------

    private const string FamilyKey = "MatFamily.Context";

    private static FamilyContext Family(HttpContext http) => (FamilyContext)http.Items[FamilyKey]!;

    /// <summary>The circle of the address, for a member; anybody else gets 404. A value of the request that does not fit answers 422 with its field.</summary>
    private static async ValueTask<object?> CircleAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var id = long.Parse((string)http.Request.RouteValues["circleId"]!, CultureInfo.InvariantCulture);
        if (await http.RequestServices.GetRequiredService<CircleService>().ContextAsync(id, http.RequestAborted) is not { } family)
        {
            return Fail(ApiFailure.NotFound());
        }

        http.Items[FamilyKey] = family;
        try
        {
            return await next(context);
        }
        catch (ApiBodyException ex)
        {
            return Fail(ApiFailure.Invalid(ex.Field, Localization.Text.T("Api.Apps.Invalid", ex.Field)));
        }
    }

    private static async Task<IResult> ListAsync(long id, HttpContext http, ListService lists, int status = StatusCodes.Status200OK, IReadOnlyList<long>? added = null)
    {
        if (await lists.FindAsync(Family(http), id, http.RequestAborted) is not { } list)
        {
            return Fail(ApiFailure.NotFound());
        }

        var items = await lists.ItemsAsync(Family(http), list, http.RequestAborted);
        return Ok(new ListDetail(Records.Of(new ListInfo(list.Id, list.Name, list.Kind, list.Color, items.Count(i => !i.IsDone), items.Count(i => i.IsDone))), [.. items.Select(Records.Of)], added), status);
    }

    private static async Task<IResult> PostAsync(long id, HttpContext http, BoardService board, int status = StatusCodes.Status200OK)
        => await board.FindAsync(Family(http), id, http.RequestAborted) is { } post ? Ok(Records.Of(Family(http), post), status) : Fail(ApiFailure.NotFound());

    private static InviteRecord Invitation(Invite i, string root, LinkGenerator links)
        => new(i.Id, root + links.GetPathByPage("/Family/Join", values: new { token = i.Token }), Records.Name(i.Role), i.MemberId, i.ExpiresDate);

    /// <summary>The address of the installation: the one it is reached at from outside, else the one of the request.</summary>
    internal static async Task<string> RootAsync(HttpContext http, IFamilyHost host)
        => (await host.PublicUrlAsync(http.RequestAborted))?.TrimEnd('/') ?? $"{http.Request.Scheme}://{http.Request.Host}{http.Request.PathBase}";

    private static Repeat? Rule(ApiBody b) => b.Text("rule") is { Length: > 0 } rule ? Repeat.Parse(rule) ?? throw new ApiBodyException("rule") : null;

    private static T? Choice<T>(ApiBody b, string name)
        where T : struct, Enum
        => b.Text(name) is { } text ? Records.Parse<T>(text) ?? throw new ApiBodyException(name) : null;

    private static DateOnly? Query(string? text, string name) => string.IsNullOrEmpty(text) ? null : Dates.ParseIso(text) ?? throw new ApiBodyException(name);

    private static async Task<IReadOnlyList<byte[]>> PicturesAsync(HttpContext http, string name)
    {
        if (!http.Request.HasFormContentType)
        {
            return [];
        }

        return await PhotoService.ReadAsync((await http.Request.ReadFormAsync(http.RequestAborted)).Files.GetFiles(name), http.RequestAborted);
    }

    public static IResult Ok(object value, int status = StatusCodes.Status200OK) => Results.Json(value, Json, statusCode: status);

    private static IResult Answer<T>(Outcome<T> outcome, Func<T, object> write, int status = StatusCodes.Status200OK) => outcome.Problem is { } problem ? Fail(problem) : Ok(write(outcome.Value!), status);

    private static IResult Done(Problem? problem) => problem is null ? Results.NoContent() : Fail(problem);

    private static IResult Fail(Problem problem) => Fail(ApiFailure.From(problem));

    public static IResult Fail(ApiFailure failure)
        => Results.Json(failure.Field is null ? new { error = failure.Error, message = failure.Message } : (object)new { error = failure.Error, message = failure.Message, field = failure.Field },
            Json, statusCode: failure.Status);

    public static IResult Error(int status, string error, string message) => Fail(new ApiFailure(status, error, message));

    public static IResult BadBody() => Error(StatusCodes.Status400BadRequest, "invalid_body", Localization.Text.T("Api.Apps.Body"));

    private static async Task<IResult> WithBodyAsync(HttpContext http, Func<ApiBody, Task<IResult>> work)
    {
        try
        {
            return await BodyAsync(http) is { } body ? await work(body) : BadBody();
        }
        catch (ApiBodyException ex)
        {
            return Fail(ApiFailure.Invalid(ex.Field, Localization.Text.T("Api.Apps.Invalid", ex.Field)));
        }
    }

    /// <summary>The fields of the request: a JSON object (an empty body is an empty object) or a form; null when it is neither or too big.</summary>
    public static async Task<ApiBody?> BodyAsync(HttpContext http)
    {
        if (http.Request.HasFormContentType)
        {
            if (http.Features.Get<IHttpMaxRequestBodySizeFeature>() is { IsReadOnly: false } limit)
            {
                limit.MaxRequestBodySize = MaxUpload;
            }

            try
            {
                return ApiBody.From(await http.Request.ReadFormAsync(http.RequestAborted));
            }
            catch (Exception ex) when (ex is InvalidDataException or BadHttpRequestException)
            {
                return null;
            }
        }

        if (http.Request.ContentLength is > MaxBody)
        {
            return null;
        }

        using var buffer = new MemoryStream();
        var chunk = new byte[16384];
        int read;
        while ((read = await http.Request.Body.ReadAsync(chunk, http.RequestAborted)) > 0)
        {
            buffer.Write(chunk, 0, read);
            if (buffer.Length > MaxBody)
            {
                return null;
            }
        }

        if (buffer.ToArray().All(b => b is (byte)' ' or (byte)'\n' or (byte)'\r' or (byte)'\t'))
        {
            return ApiBody.Empty;
        }

        try
        {
            using var doc = JsonDocument.Parse(buffer.ToArray());
            return ApiBody.From(doc.RootElement);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    public static string? Text(ApiBody body, string name)
    {
        try
        {
            return body.Text(name);
        }
        catch (ApiBodyException)
        {
            return null;
        }
    }

    /// <summary>The API answers with its own JSON: the status pages of the browser stay out of it, and nothing is kept by a cache.</summary>
    private static ValueTask<object?> PlainAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        if (context.HttpContext.Features.Get<IStatusCodePagesFeature>() is { } pages)
        {
            pages.Enabled = false;
        }

        context.HttpContext.Response.Headers.CacheControl = "no-store";
        return next(context);
    }

    /// <summary>Answers in the language of the person (their account; without one the device's Accept-Language).</summary>
    private static ValueTask<object?> LanguageAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var http = context.HttpContext;
        var language = http.RequestServices.GetRequiredService<CurrentPerson>().Language;
        CultureInfo.CurrentUICulture = Languages.UiCulture(Languages.IsSupported(language) ? language! : http.Request.Headers.AcceptLanguage.ToString());
        return next(context);
    }

    /// <summary>The rate limit of the calls: per token (600 a minute).</summary>
    public static void AddAppsRateLimits(Microsoft.AspNetCore.RateLimiting.RateLimiterOptions o)
    {
        o.AddPolicy(CallPolicy, http => System.Threading.RateLimiting.RateLimitPartition.GetFixedWindowLimiter(
            http.Request.Headers.Authorization.ToString() is { Length: > 0 } token ? Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(token))) : http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new System.Threading.RateLimiting.FixedWindowRateLimiterOptions { PermitLimit = 600, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    }

    /// <summary>A refused call of the API for apps answers JSON like every other error, in the language the device asks for (it is refused before anybody knows whose it is).</summary>
    public static async ValueTask RejectedAsync(Microsoft.AspNetCore.RateLimiting.OnRejectedContext context, CancellationToken ct)
    {
        var http = context.HttpContext;
        if (http.Request.Path.StartsWithSegments(http.RequestServices.GetRequiredService<Hosting.FamilyAddresses>().AppApi))
        {
            if (http.Features.Get<IStatusCodePagesFeature>() is { } pages)
            {
                pages.Enabled = false;
            }

            CultureInfo.CurrentUICulture = Languages.UiCulture(http.Request.Headers.AcceptLanguage.ToString());
            http.Response.ContentType = "application/json; charset=utf-8";
            await http.Response.WriteAsync(JsonSerializer.Serialize(new { error = "rate_limited", message = Localization.Text.T("Api.Apps.TooMany") }, Json), ct);
        }
    }

}
