using MatFamily.Localization;
using MatFamily.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.AspNetCore.RateLimiting;

namespace MatFamily.Pages.Account;

/// <summary>
/// Registering. The first account of an installation is its administrator; later accounts while the administrator keeps the registration open, or with an invitation into a
/// circle (<c>returnUrl=/Join/…</c>): whoever is asked to join needs an account.
/// </summary>
[EnableRateLimiting("signin")]
public sealed class RegisterModel(AccountService accounts, SessionService sessions, CircleService circles) : PageModel
{
    [BindProperty] public string DisplayName { get; set; } = string.Empty;

    [BindProperty] public string Email { get; set; } = string.Empty;

    [BindProperty] public string Password { get; set; } = string.Empty;

    [BindProperty] public string TimeZone { get; set; } = "Europe/Berlin";

    [BindProperty(SupportsGet = true)] public string ReturnUrl { get; set; } = string.Empty;

    public bool First { get; private set; }

    public bool Open { get; private set; }

    /// <summary>The invitation the person came with; it opens the registration.</summary>
    public InviteInfo? Invite { get; private set; }

    /// <summary>The person came with an invitation that does not work any more.</summary>
    public bool InviteEnded { get; private set; }

    private async Task LoadAsync()
    {
        First = !await accounts.AnyUserAsync();
        Invite = await InviteAsync(circles, ReturnUrl);
        InviteEnded = Invite is null && InviteOf(ReturnUrl) is not null;
        Open = First || (await accounts.SettingsAsync()).RegistrationOpen || Invite is not null;
    }

    /// <summary>The invitation of the address the person came with, while it works.</summary>
    internal static async Task<InviteInfo?> InviteAsync(CircleService circles, string? returnUrl) => InviteOf(returnUrl) is { } token ? await circles.LookAsync(token) : null;

    private static Guid? InviteOf(string? returnUrl)
        => returnUrl is not null && returnUrl.StartsWith("/Join/", StringComparison.OrdinalIgnoreCase) && Guid.TryParse(returnUrl["/Join/".Length..], out var token) ? token : null;

    public async Task OnGetAsync() => await LoadAsync();

    public async Task<IActionResult> OnPostAsync()
    {
        await LoadAsync();
        if (!Open)
        {
            return Page();
        }

        if (string.IsNullOrWhiteSpace(DisplayName))
        {
            ModelState.AddModelError(nameof(DisplayName), Text.T("Account.Name.Required"));
            return Page();
        }

        var (user, error) = await accounts.RegisterAsync(Email, DisplayName, Password, TimeZone, language: Languages.Current);
        if (user is null)
        {
            ModelState.AddModelError(error!.Field, error.Message);
            return Page();
        }

        await sessions.SignInAsync(HttpContext, user, remember: true);
        return LocalRedirect(Url.IsLocalUrl(ReturnUrl) ? ReturnUrl : "/Home");
    }
}
