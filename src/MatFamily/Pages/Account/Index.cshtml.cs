using MatFamily.Controls;
using MatFamily.Localization;
using MatFamily.Services;
using Microsoft.AspNetCore.Mvc;

namespace MatFamily.Pages.Account;

/// <summary>The profile: name, language, time zone and the look. The theme button of the menu saves here too (handler Theme).</summary>
public sealed class IndexModel(AccountService accounts) : AppPageModel
{
    [BindProperty] public string DisplayName { get; set; } = string.Empty;

    [BindProperty] public string Language { get; set; } = string.Empty;

    [BindProperty] public string TimeZone { get; set; } = string.Empty;

    [BindProperty] public string Scheme { get; set; } = "standard";

    public string Email { get; private set; } = string.Empty;

    public List<Choice> Zones { get; } = Dates.ZoneIds.Select(z => new Choice(z, z.Replace('_', ' '))).ToList();

    public List<Choice> LanguageChoices { get; } = [new(string.Empty, Text.T("Common.Language.Auto")), .. Languages.Supported.Select(l => new Choice(l.Code, l.Name))];

    public List<Choice> Schemes { get; } =
    [
        new("standard", Text.T("Settings.Scheme.Standard")), new("paper", Text.T("Settings.Scheme.Paper")),
        new("contrast", Text.T("Settings.Scheme.Contrast")), new("oled", Text.T("Settings.Scheme.Oled")),
    ];

    public async Task OnGetAsync()
    {
        var account = (await accounts.FindAsync(UserId, HttpContext.RequestAborted))!;
        (DisplayName, Language, TimeZone, Scheme, Email) = (account.DisplayName, account.Language, account.TimeZone, account.Scheme, account.Email);
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (await accounts.SaveProfileAsync(UserId, DisplayName, Language, TimeZone, Scheme) is { } problem)
        {
            ModelState.AddModelError(problem.Field, problem.Message);
            Email = (await accounts.FindAsync(UserId, HttpContext.RequestAborted))!.Email;
            return Page();
        }

        var language = Languages.IsSupported(Language) ? Languages.Normalize(Language) : string.Empty;
        if (language.Length > 0)
        {
            AccountLanguage.SetCookie(Response, language, Request.IsHttps);
        }
        else
        {
            Response.Cookies.Delete(AccountLanguage.CookieName);
        }

        // the message is written in the language just chosen
        Flash(language.Length > 0 ? Languages.In(language, () => Text.T("Common.Saved")) : Text.T("Common.Saved"));
        return LocalRedirect("/Account");
    }

    /// <summary>The theme button of the menu (system, light, dark), saved per person.</summary>
    public async Task<IActionResult> OnPostThemeAsync(string theme)
    {
        await accounts.SaveThemeAsync(UserId, theme);
        return new NoContentResult();
    }
}
