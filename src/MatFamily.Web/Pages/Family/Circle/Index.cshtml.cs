using MatFamily.Data;
using MatFamily.Hosting;
using MatFamily.Localization;
using MatFamily.Services;
using Microsoft.AspNetCore.Mvc;

namespace MatFamily.Pages.Circle;

/// <summary>Who belongs to the circle, and the invitations that are open.</summary>
public sealed class IndexModel(CircleService circles, IFamilyHost host) : FamilyPageModel
{
    public List<Invite> Invites { get; private set; } = [];

    private string Root { get; set; } = string.Empty;

    public string Address(Invite invite) => Root + Url.Page("/Family/Join", new { token = invite.Token });

    public async Task OnGetAsync()
    {
        if (Family.IsAdmin)
        {
            Invites = await circles.InvitesAsync(Family, HttpContext.RequestAborted);
            Root = await Api.AppsApi.RootAsync(HttpContext, host);
        }
    }

    public async Task<IActionResult> OnPostRevokeAsync(long id)
        => After(await circles.RevokeAsync(Family, id, HttpContext.RequestAborted), RedirectToPage("/Family/Circle/Index"), Text.T("Invites.Revoked"));
}
