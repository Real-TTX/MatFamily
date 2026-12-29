using MatFamily.Data;
using MatFamily.Localization;
using MatFamily.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace MatFamily.Pages;

/// <summary>A page about the circle the person looks at. Somebody without a circle makes one first.</summary>
public abstract class FamilyPageModel : AppPageModel
{
    public FamilyContext Family { get; private set; } = null!;

    /// <summary>The person's time zone, for the moments a page shows.</summary>
    public string Zone => Me.TimeZone;

    [NonHandler]
    public override async Task OnPageHandlerExecutionAsync(PageHandlerExecutingContext context, PageHandlerExecutionDelegate next)
    {
        Me.Tab = Request.Headers[LiveService.TabHeader].ToString();
        if (await HttpContext.RequestServices.GetRequiredService<CircleService>().ContextAsync(ct: HttpContext.RequestAborted) is not { } family)
        {
            context.Result = RedirectToPage("/Family/Circle/New");
            return;
        }

        Family = family;
        await base.OnPageHandlerExecutionAsync(context, next);
    }

    /// <summary>What the page shows besides its fields (choices, lists), loaded again when a form comes back with a problem.</summary>
    protected virtual Task ShowAsync() => Task.CompletedTask;

    /// <summary>The page again, with the problem at its field.</summary>
    protected async Task<IActionResult> RefusedAsync(Problem problem)
    {
        if (problem.NotFound)
        {
            return NotFound();
        }

        ModelState.AddModelError(problem.Field, problem.Message);
        await ShowAsync();
        return Page();
    }

    /// <summary>A click that needs no form of its own (check off, like, delete): what went wrong is a message, then the person is back on <paramref name="then"/>.</summary>
    protected IActionResult After(Problem? problem, IActionResult then, string? done = null)
    {
        if (problem is { NotFound: true })
        {
            return NotFound();
        }

        if (problem is not null)
        {
            FlashError(problem.Message);
        }
        else if (done is not null)
        {
            Flash(done);
        }

        return then;
    }

    protected static DateOnly? Day(string? text) => Dates.ParseIso(text);

    /// <summary>A typed day: empty is null, one that is not a day is a problem at its field.</summary>
    protected DateOnly? Day(string? text, string field) => Read(text, field, Dates.ParseIso);

    protected TimeOnly? Time(string? text, string field) => Read(text, field, Dates.ParseTime);

    protected static string Named(string key, string name) => Text.T(key, name);

    private T? Read<T>(string? text, string field, Func<string?, T?> parse)
        where T : struct
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var value = parse(text);
        if (value is null)
        {
            ModelState.AddModelError(field, Text.T("Problem.Date"));
        }

        return value;
    }
}
