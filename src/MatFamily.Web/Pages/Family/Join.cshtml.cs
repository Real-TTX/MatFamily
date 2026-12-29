using MatFamily.Localization;
using MatFamily.Services;
using Microsoft.AspNetCore.Mvc;

namespace MatFamily.Pages;

/// <summary>The address of an invitation: which circle, by whom, and yes. Whoever is not signed in signs in or registers first and comes back here.</summary>
public sealed class JoinModel(CircleService circles) : AppPageModel
{
    public InviteInfo? Invite { get; private set; }

    public async Task<IActionResult> OnGetAsync(Guid token)
    {
        Invite = await circles.LookAsync(token, HttpContext.RequestAborted);
        if (Invite is { AlreadyMember: true })
        {
            await circles.SwitchAsync(Invite.CircleId, HttpContext.RequestAborted);
            return RedirectToPage("/Family/Home");
        }

        return Page();
    }

    public async Task<IActionResult> OnPostAsync(Guid token)
    {
        var joined = await circles.JoinAsync(token, HttpContext.RequestAborted);
        if (joined.Problem is { } problem)
        {
            FlashError(problem.Message);
            return RedirectToPage("/Family/Join", new { token });
        }

        Flash(Text.T("Join.Welcome"));
        return RedirectToPage("/Family/Home");
    }
}
