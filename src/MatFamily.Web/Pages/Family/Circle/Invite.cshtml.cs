using System.Globalization;
using MatFamily.Controls;
using MatFamily.Data;
using MatFamily.Localization;
using MatFamily.Services;
using Microsoft.AspNetCore.Mvc;

namespace MatFamily.Pages.Circle;

/// <summary>An invitation is an address to pass on: for somebody new, or for a member who gets an account of their own.</summary>
public sealed class InviteModel(CircleService circles) : FamilyPageModel
{
    [BindProperty] public string? MemberId { get; set; }

    [BindProperty] public string Role { get; set; } = nameof(MemberRole.Adult);

    public List<Choice> Who { get; private set; } = [];

    public List<Choice> Roles { get; private set; } = [];

    public IActionResult OnGet(long? member)
    {
        if (!Family.IsAdmin)
        {
            return RedirectToPage("/Family/Circle/Index");
        }

        MemberId = Family.Member(member) is { PersonId: null } m ? m.Id.ToString(CultureInfo.InvariantCulture) : null;
        Show();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var made = await circles.InviteAsync(Family, Enum.TryParse<MemberRole>(Role, out var role) ? role : MemberRole.Adult,
            long.TryParse(MemberId, CultureInfo.InvariantCulture, out var id) ? id : null, HttpContext.RequestAborted);
        if (made.Problem is { } problem)
        {
            return await RefusedAsync(problem);
        }

        Flash(Text.T("Invites.Made"));
        return RedirectToPage("/Family/Circle/Index", null, null, "invites");
    }

    protected override Task ShowAsync()
    {
        Show();
        return Task.CompletedTask;
    }

    private void Show()
    {
        Who = [new(string.Empty, Text.T("Invites.Somebody")), .. Family.Members.Where(m => m.PersonId is null).Select(m => new Choice(m.Id.ToString(CultureInfo.InvariantCulture), m.Name, null, m.Color))];
        Roles = [.. Enum.GetValues<MemberRole>().Select(r => new Choice(r.ToString(), FamilyText.RoleName(r), Text.T("Role." + r + ".Hint")))];
    }
}
