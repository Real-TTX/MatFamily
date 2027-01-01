using System.Threading.RateLimiting;
using MatFamily.Api;
using MatFamily.Data;
using MatFamily.Localization;
using MatFamily.Services;
using MatFamily.Services.Apps;
using MatFamily.Services.Notifications;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Razor.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Localization;

namespace MatFamily.Hosting;

/// <summary>
/// What a host does to carry MatFamily (MatDesign docs/PRODUCT-MODULES.md section 1): register its services next to its own <see cref="IFamilyHost"/>, add its rate limits,
/// run its migrations, map its endpoints. The pages come with the assembly (Razor class library); the host maps its Razor Pages and draws its layout with
/// the partials <c>_MatFamilyHead</c> and <c>_MatFamilyShell</c>.
/// </summary>
public static class MatFamilyWeb
{
    /// <summary>MatFamily's services. The host registers its <see cref="IFamilyHost"/> (scoped) itself.</summary>
    public static IServiceCollection AddMatFamilyWeb(this IServiceCollection services, Action<FamilyAddresses>? addresses = null)
    {
        var where = new FamilyAddresses();
        addresses?.Invoke(where);
        services.AddSingleton(where);

        services.AddDbContext<MatFamilyDb>((sp, o) => MatFamilyDb.Use(o, sp.GetRequiredService<IFamilyHost>().ConnectionString));
        services.AddSingleton<IStringLocalizer<SharedResource>, CatalogLocalizer<SharedResource>>();
        services.AddScoped<CurrentPerson>();
        services.AddScoped<PeopleService>();
        services.AddScoped<PersonDataService>();
        services.AddScoped<CircleService>();
        services.AddScoped<CalendarService>();
        services.AddScoped<ListService>();
        services.AddScoped<PhotoService>();
        services.AddScoped<KitchenService>();
        services.AddScoped<BoardService>();
        services.AddScoped<HomeService>();
        services.AddScoped<FeedService>();
        services.AddScoped<FamilyHousekeeping>();
        services.AddSingleton<LiveService>();
        services.AddScoped<PushService>();
        services.AddSingleton<NotificationService>();
        services.AddHostedService(sp => sp.GetRequiredService<NotificationService>());
        // no loggers: they would write the address of every browser, which is its secret. PushService says what failed, with the number of the device
        services.AddHttpClient(PushService.HttpClientName, c => c.Timeout = TimeSpan.FromSeconds(15)).RemoveAllLoggers();
        return services;
    }

    /// <summary>MatFamily's rate limits: the calendar address per caller (30 a minute), the API for apps per token (600 a minute). A refused call of the API for apps answers JSON.</summary>
    public static void AddMatFamilyRateLimits(this RateLimiterOptions o)
    {
        AppsApi.AddAppsRateLimits(o);
        o.AddPolicy(FamilyApi.FeedPolicy, http => RateLimitPartition.GetFixedWindowLimiter(
            http.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1), QueueLimit = 0 }));
    }

    /// <summary>Runs MatFamily's migrations (schema matfamily, history matfamily.__EFMigrationsHistory) on the host's database.</summary>
    public static async Task MigrateMatFamilyAsync(this IServiceProvider services, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<MatFamilyDb>().Database.MigrateAsync(ct);
    }

    /// <summary>The Razor Pages of MatFamily.Web, as page names (<c>/Family/Home</c>, <c>/Family/Lists/View</c>): what a host serves of MatFamily, and checks against its own pages.</summary>
    public static IReadOnlyList<string> PageNames { get; } = [.. new RazorCompiledItemLoader().LoadItems(typeof(MatFamilyWeb).Assembly)
        .Where(i => i.Kind == "mvc.1.0.razor-page" && i.Identifier.StartsWith("/Pages/", StringComparison.Ordinal))
        .Select(i => i.Identifier["/Pages".Length..^".cshtml".Length])
        .Order(StringComparer.Ordinal)];

    /// <summary>
    /// Serves MatFamily's pages under a base path (<paramref name="prefix"/>, e.g. <c>Family</c>: <c>/Family/Home</c>) and leaves the host's own pages alone; links made with
    /// <c>asp-page</c>/<c>Url.Page</c> follow. A host at <c>/</c> (the standalone MatFamily) adds none.
    /// </summary>
    public static void PrefixPages(this PageConventionCollection conventions, string prefix)
    {
        var mine = PageNames.ToHashSet(StringComparer.Ordinal);
        var trimmed = prefix.Trim('/');
        conventions.AddFolderRouteModelConvention("/", model =>
        {
            if (!mine.Contains(model.ViewEnginePath))
            {
                return;
            }

            foreach (var selector in model.Selectors)
            {
                // the pages name their routes from the root (@page "/Home"): the prefix goes in front of the path, not of an override
                if (selector.AttributeRouteModel is { } route)
                {
                    var path = (route.Template ?? string.Empty).TrimStart('~').TrimStart('/');
                    route.Template = path.Length == 0 ? trimmed : trimmed + "/" + path;
                }
            }
        });
    }

    /// <summary>The endpoints of MatFamily's pages (the browser API with push, behind the host's sign-in) and the calendar address (its key is the only key).</summary>
    public static void MapMatFamilyWeb(this IEndpointRouteBuilder routes)
    {
        routes.MapFamilyApi();
        routes.MapPushApi();
    }
}
