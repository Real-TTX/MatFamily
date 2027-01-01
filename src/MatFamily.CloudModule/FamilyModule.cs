using MatCloud.Modules;
using MatFamily.Api;
using MatFamily.Data;
using MatFamily.Hosting;
using MatFamily.Localization;
using MatFamily.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationModels;
using Microsoft.AspNetCore.RateLimiting;

namespace MatFamily.CloudModule;

/// <summary>
/// MatFamily in MatCloud (MatDesign docs/PRODUCT-MODULES.md): the module <c>family</c> is MatFamily.Web, hosted a second time. This adapter only translates: MatCloud's
/// accounts become MatFamily's people (<see cref="CloudFamilyHost"/>), the pages live under <c>/Family</c>, what they fetch under <c>/live/family</c>, the API for apps
/// (docs/APP-API.md) under <c>/api/v1/family</c> behind MatCloud's device tokens of the app <c>family</c>. A circle is shared by invitation only, between accounts of
/// this MatCloud. Usage, erasure and housekeeping are MatFamily's.
/// </summary>
public sealed class FamilyModule : ICloudModule
{
    public const string Id = "family";

    public const string HomePath = "/Family";

    /// <summary>The one page of the adapter: what MatFamily keeps about the person, as a file.</summary>
    public const string DataPage = "/Family/Cloud/Data";

    private const string Worker = HomePath + "/sw.js";

    private const string AppApi = "/api/v1/" + Id;

    public string AppId => Id;

    public string Home => HomePath;

    public string Icon => "users";

    public string MenuTitle => "Familie";

    public string MenuPartial => "_FamilyCloudMenu";

    public IReadOnlyList<string> Stylesheets => ["/_content/MatFamily.Web/css/app.css"];

    public IReadOnlyList<Type> DbContexts => [typeof(MatFamilyDb)];

    public void AddServices(IServiceCollection services)
    {
        TextCatalog.AddSource(typeof(FamilyModule).Assembly);
        services.AddHttpContextAccessor();
        services.AddScoped<CloudFamilyHost>();
        services.AddScoped<IFamilyHost>(sp => sp.GetRequiredService<CloudFamilyHost>());
        services.AddScoped<FamilyEdge>();
        services.AddMatFamilyWeb(o =>
        {
            o.BrowserApi = "/live/" + Id;
            o.AppApi = AppApi;
            o.Feed = AppApi + "/calendar";
            o.Worker = Worker;
        });

        // MatFamily's rate limits (the calls of a device per token, the calendar address per caller) join the host's. What is refused there answers as docs/APP-API.md says
        // (rate_limited), every other path as the host does: after the host's own options, which are set later than the services of a module
        services.Configure<RateLimiterOptions>(o => o.AddMatFamilyRateLimits());
        services.PostConfigure<RateLimiterOptions>(o =>
        {
            var host = o.OnRejected;
            o.OnRejected = (context, ct) => context.HttpContext.Request.Path.StartsWithSegments(AppApi) ? AppsApi.RejectedAsync(context, ct) : host?.Invoke(context, ct) ?? ValueTask.CompletedTask;
        });
    }

    public void ConfigurePages(PageConventionCollection conventions)
    {
        conventions.PrefixPages(HomePath);
        conventions.AddFolderApplicationModelConvention("/", model =>
        {
            if (model.ViewEnginePath == DataPage || MatFamilyWeb.PageNames.Contains(model.ViewEnginePath))
            {
                model.Filters.Add(new ServiceFilterAttribute(typeof(FamilyEdge)));
            }
        });
    }

    public void MapEndpoints(IEndpointRouteBuilder routes)
    {
        routes.MapGroup(string.Empty).AddEndpointFilter(FamilyEdge.EndpointAsync).MapMatFamilyWeb();

        var devices = routes.ServiceProvider.GetRequiredService<IDeviceRoutes>();
        routes.AppsGroup().MapAppsApi(group => devices.ForApp(group, Id).AddEndpointFilter(FamilyEdge.DeviceAsync));

        routes.MapGet(HomePath, () => Results.LocalRedirect(HomePath + "/Home")).RequireAuthorization().ExcludeFromDescription();
        routes.MapGet(Worker, (HttpContext http) =>
        {
            http.Response.Headers.CacheControl = "no-cache";
            return Results.Stream(typeof(FamilyModule).Assembly.GetManifestResourceStream("MatFamily.CloudModule.sw.js")!, "text/javascript; charset=utf-8");
        }).AllowAnonymous().ExcludeFromDescription();
    }

    public async Task<int> MaintainAsync(IServiceProvider services, CancellationToken ct)
    {
        var cleaned = await services.GetRequiredService<FamilyHousekeeping>().CleanUpAsync(DateTime.UtcNow, ct);
        return cleaned.Circles + cleaned.Records + cleaned.People;
    }

    public Task DeleteDataAsync(IServiceProvider services, long userId, CancellationToken ct) => services.GetRequiredService<PersonDataService>().EraseAsync(userId, ct);

    public Task<AppUsage> UsageAsync(IServiceProvider services, long userId, CancellationToken ct) => UsageAsync(services, (long?)userId, ct);

    public Task<AppUsage> TotalUsageAsync(IServiceProvider services, CancellationToken ct) => UsageAsync(services, null, ct);

    private static async Task<AppUsage> UsageAsync(IServiceProvider services, long? userId, CancellationToken ct)
    {
        var used = await services.GetRequiredService<PersonDataService>().UsageAsync(userId, ct);
        return new AppUsage(used.Items, used.Bytes, used.LastChange);
    }
}
