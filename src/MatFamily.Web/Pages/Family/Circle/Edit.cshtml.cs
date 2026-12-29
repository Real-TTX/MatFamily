using MatFamily.Localization;
using MatFamily.Services;
using Microsoft.AspNetCore.Mvc;

namespace MatFamily.Pages.Circle;

public sealed class EditModel(CircleService circles) : FamilyPageModel
{
    [BindProperty] public string? Name { get; set; }

    [BindProperty] public string Color { get; set; } = string.Empty;

    public IActionResult OnGet()
    {
        (Name, Color) = (Family.Circle.Name, Family.Circle.Color);
        return Family.IsAdmin ? Page() : RedirectToPage("/Family/Circle/Index");
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var saved = await circles.UpdateAsync(Family, Name, Color, HttpContext.RequestAborted);
        return saved.Problem is { } problem ? await RefusedAsync(problem) : RedirectToPage("/Family/Circle/Index");
    }

    public async Task<IActionResult> OnPostDeleteAsync()
        => After(await circles.DeleteAsync(Family, HttpContext.RequestAborted), RedirectToPage("/Family/Home"), Text.T("Circle.Deleted"));
}
