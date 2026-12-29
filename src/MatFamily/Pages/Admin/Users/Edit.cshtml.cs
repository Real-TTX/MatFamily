using MatFamily.Localization;
using MatFamily.Controls;
using MatFamily.Data;
using MatFamily.Services;
using Microsoft.AspNetCore.Mvc;

namespace MatFamily.Pages.Admin.Users;

/// <summary>An account: name, address, role, locked or not, a new password. The last active administrator cannot lose the role, be locked or be deleted.</summary>
public sealed class EditModel(AccountService accounts, SessionService sessions, MatFamily.Services.Auth.AccountDataService accountData) : AppPageModel
{
    [BindProperty(SupportsGet = true)] public long? Id { get; set; }

    [BindProperty] public string DisplayName { get; set; } = string.Empty;

    [BindProperty] public string Email { get; set; } = string.Empty;

    [BindProperty] public UserRole Role { get; set; } = UserRole.User;

    [BindProperty] public bool IsActive { get; set; } = true;

    [BindProperty] public string Password { get; set; } = string.Empty;

    public bool IsNew => Id is null;

    public bool IsSelf => Id == UserId;

    public List<Choice> Roles { get; } = [new("User", Text.T("Common.Role.User")), new("Admin", Text.T("Common.Role.Admin"))];

    public async Task<IActionResult> OnGetAsync()
    {
        if (Id is { } id)
        {
            if (await accounts.FindAsync(id, HttpContext.RequestAborted) is not { } account)
            {
                return NotFound();
            }

            (DisplayName, Email, Role, IsActive) = (account.DisplayName, account.Email, account.Role, account.IsActive);
        }

        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        FieldError? problem;
        if (Id is not { } id)
        {
            var (created, error) = await accounts.RegisterAsync(Email, DisplayName, Password, Me.TimeZone, Role, Languages.Current);
            problem = error;
            if (created is not null)
            {
                if (!IsActive)
                {
                    await accounts.UpdateAsync(created.Id, new AccountInput(DisplayName, Email, Role, false, string.Empty));
                }

                Flash(Text.T("Users.Created", created.Email));
                return LocalRedirect("/Admin/Users");
            }
        }
        else if (await accounts.FindAsync(id, HttpContext.RequestAborted) is null)
        {
            return NotFound();
        }
        else if ((problem = await accounts.UpdateAsync(id, new AccountInput(DisplayName, Email, Role, IsActive, Password))) is null)
        {
            if (!IsActive || Password.Length > 0)
            {
                await sessions.RevokeAllAsync(id, IsSelf ? SessionService.CurrentSessionId(HttpContext) : null);
            }

            Flash(Text.T("Common.Saved"));
            return LocalRedirect("/Admin/Users");
        }

        ModelState.AddModelError(problem!.Field, problem.Message);
        return Page();
    }

    public async Task<IActionResult> OnPostDeleteAsync()
    {
        if (Id is not { } id || await accounts.FindAsync(id, HttpContext.RequestAborted) is not { } account)
        {
            return NotFound();
        }

        if (id == UserId || await accounts.IsLastAdminAsync(id))
        {
            FlashError(Text.T("Users.CannotDelete"));
            return LocalRedirect($"/Admin/Users/Edit?id={id}");
        }

        // the account and its data go for good (GDPR Art. 17, the same as when the person deletes it); what the circles share stays with them
        await sessions.RevokeAllAsync(id);
        await accountData.EraseAsync(id);
        Flash(Text.T("Users.Deleted", account.DisplayName));
        return LocalRedirect("/Admin/Users");
    }
}
