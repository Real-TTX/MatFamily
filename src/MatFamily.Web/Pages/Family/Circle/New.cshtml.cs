using MatFamily.Services;
using Microsoft.AspNetCore.Mvc;

namespace MatFamily.Pages.Circle;

/// <summary>A new circle: the first page of somebody who is in none yet. And the change to another one of the person's circles (from the menu).</summary>
public sealed class NewModel(CircleService circles) : AppPageModel
{
    [BindProperty] public string? Name { get; set; }

    public bool IsFirst { get; private set; }

    public async Task OnGetAsync() => IsFirst = await circles.ContextAsync(ct: HttpContext.RequestAborted) is null;

    public async Task<IActionResult> OnPostAsync()
    {
        var made = await circles.CreateAsync(Name, Palette.Colors[0], HttpContext.RequestAborted);
        if (made.Problem is { } problem)
        {
            await OnGetAsync();
            ModelState.AddModelError(problem.Field, problem.Message);
            return Page();
        }

        // next: who belongs to it
        return RedirectToPage("/Family/Circle/Index");
    }

    public async Task<IActionResult> OnPostSwitchAsync(long id) => await circles.SwitchAsync(id, HttpContext.RequestAborted) ? RedirectToPage("/Family/Home") : NotFound();
}
