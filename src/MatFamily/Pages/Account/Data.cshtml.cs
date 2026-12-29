using MatFamily.Localization;
using MatFamily.Services;
using MatFamily.Services.Auth;
using Microsoft.AspNetCore.Mvc;

namespace MatFamily.Pages.Account;

/// <summary>The data of the person (GDPR): download everything as JSON (Art. 15/20), and delete the account for good (Art. 17) after the password.</summary>
public sealed class DataModel(AccountService accounts, AccountDataService data, SessionService sessions, CurrentUser account) : AppPageModel
{
    [BindProperty] public string Password { get; set; } = string.Empty;

    public string Email => account.Snapshot!.Email;

    public void OnGet()
    {
    }

    /// <summary>The export: a file to keep or to take to another app.</summary>
    public async Task<IActionResult> OnGetExportAsync()
    {
        var json = await data.ExportAsync(UserId, HttpContext.RequestAborted);
        return File(json, "application/json", $"matfamily-{Dates.Iso(Today)}.json");
    }

    public async Task<IActionResult> OnPostDeleteAsync()
    {
        var id = UserId;
        if (!await accounts.VerifyAsync(id, Password))
        {
            ModelState.AddModelError(nameof(Password), Text.T("Data.Delete.WrongPassword"));
            return Page();
        }

        if (await accounts.IsLastAdminAsync(id))
        {
            ModelState.AddModelError(string.Empty, Text.T("Data.Delete.LastAdmin"));
            return Page();
        }

        await sessions.SignOutAsync(HttpContext);
        await data.EraseAsync(id);
        TempData["Flash"] = Text.T("Data.Delete.Done");
        return LocalRedirect("/Account/Login");
    }
}
