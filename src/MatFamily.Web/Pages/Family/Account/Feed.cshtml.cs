using MatFamily.Hosting;
using MatFamily.Localization;
using MatFamily.Services;
using Microsoft.AspNetCore.Mvc;

namespace MatFamily.Pages.Account;

/// <summary>The address other calendars read this one from (Apple, Google, Outlook): the person's own for this circle, made when it is wanted, ended or renewed at any time.</summary>
public sealed class FeedModel(CircleService circles, IFamilyHost host, FamilyAddresses where) : FamilyPageModel
{
    public string? Address { get; private set; }

    public async Task OnGetAsync()
        => Address = Family.Me.FeedToken is { } token ? await Api.AppsApi.RootAsync(HttpContext, host) + where.Feed + "/" + token + ".ics" : null;

    public async Task<IActionResult> OnPostAsync(bool renew)
    {
        await circles.FeedTokenAsync(Family, renew, HttpContext.RequestAborted);
        return RedirectToPage("/Family/Account/Feed");
    }

    public async Task<IActionResult> OnPostEndAsync()
    {
        await circles.EndFeedAsync(Family, HttpContext.RequestAborted);
        Flash(Text.T("Feed.Ended"));
        return RedirectToPage("/Family/Account/Feed");
    }
}
