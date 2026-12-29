using System.Globalization;
using MatCloud.Modules;
using MatFamily.Localization;
using MatFamily.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace MatFamily.CloudModule;

/// <summary>
/// The edge of MatFamily in MatCloud, around its pages and endpoints: only while the app <c>family</c> is on (else 404, as MatCloud's own pages), the pages and what they
/// fetch only for the browser of an account (a device has the API for apps, behind MatCloud's guard), in the language of the host. The account becomes its person of
/// MatFamily at its first visit, and its name follows MatCloud's (<see cref="PeopleService.EnsureAsync"/>).
/// </summary>
public sealed class FamilyEdge(ICloudAccounts accounts, ICloudAppSwitch apps, IModuleShell shell, CloudFamilyHost host, PeopleService people) : IAsyncResourceFilter
{
    public async Task OnResourceExecutionAsync(ResourceExecutingContext context, ResourceExecutionDelegate next)
    {
        if (!await OpenAsync(context.HttpContext.RequestAborted))
        {
            context.Result = new NotFoundResult();
            return;
        }

        CultureInfo.CurrentUICulture = Languages.UiCulture(shell.Language);
        await ArriveAsync(context.HttpContext.RequestAborted);
        await next();
    }

    /// <summary>The same for what the pages fetch, and for the calendar address (nobody is signed in there: its key is the only key).</summary>
    public static async ValueTask<object?> EndpointAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        var edge = context.HttpContext.RequestServices.GetRequiredService<FamilyEdge>();
        if (!await edge.OpenAsync(context.HttpContext.RequestAborted))
        {
            return Results.NotFound();
        }

        CultureInfo.CurrentUICulture = Languages.UiCulture(edge.Language);
        await edge.ArriveAsync(context.HttpContext.RequestAborted);
        return await next(context);
    }

    /// <summary>A call of the API for apps: MatCloud's guard checked the device and the switch of the app already.</summary>
    public static async ValueTask<object?> DeviceAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        await context.HttpContext.RequestServices.GetRequiredService<FamilyEdge>().ArriveAsync(context.HttpContext.RequestAborted);
        return await next(context);
    }

    private string Language => shell.Language;

    private async Task<bool> OpenAsync(CancellationToken ct) => accounts.Current is not { DeviceId: not null } && await apps.IsEnabledAsync(FamilyModule.Id, ct);

    private async Task ArriveAsync(CancellationToken ct)
    {
        if (await host.ArriveAsync(ct) is { } person)
        {
            await people.EnsureAsync(person, shell.TimeZone.Id, shell.Language, ct);
        }
    }
}
