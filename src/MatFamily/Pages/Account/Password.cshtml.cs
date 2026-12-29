using MatFamily.Localization;
using MatFamily.Services;
using Microsoft.AspNetCore.Mvc;

namespace MatFamily.Pages.Account;

/// <summary>A new password: the current one first. Every other session of the person ends.</summary>
public sealed class PasswordModel(AccountService accounts, SessionService sessions) : AppPageModel
{
    [BindProperty] public string Current { get; set; } = string.Empty;

    [BindProperty] public string New { get; set; } = string.Empty;

    [BindProperty] public string Repeat { get; set; } = string.Empty;

    public void OnGet()
    {
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (New != Repeat)
        {
            ModelState.AddModelError(nameof(Repeat), Text.T("Password.Mismatch"));
        }
        else if (await accounts.ChangePasswordAsync(UserId, Current, New) is { } problem)
        {
            ModelState.AddModelError(problem.Field, problem.Message);
        }

        if (!ModelState.IsValid)
        {
            return Page();
        }

        await sessions.RevokeAllAsync(UserId, SessionService.CurrentSessionId(HttpContext));
        Flash(Text.T("Password.Changed"));
        return LocalRedirect("/Account/Password");
    }
}
