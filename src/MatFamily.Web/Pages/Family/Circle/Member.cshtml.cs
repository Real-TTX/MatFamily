using MatFamily.Controls;
using MatFamily.Data;
using MatFamily.Localization;
using MatFamily.Services;
using Microsoft.AspNetCore.Mvc;

namespace MatFamily.Pages.Circle;

/// <summary>Somebody of the circle: an administrator changes everybody, the others themselves (not their role). Without an id: somebody new, without an account.</summary>
public sealed class MemberModel(CircleService circles) : FamilyPageModel
{
    [BindProperty(SupportsGet = true)] public long? Id { get; set; }

    [BindProperty] public string? Name { get; set; }

    [BindProperty] public string Color { get; set; } = string.Empty;

    [BindProperty] public string Role { get; set; } = nameof(MemberRole.Child);

    [BindProperty] public string? Birthday { get; set; }

    public Member? Member { get; private set; }

    public bool IsMe => Member?.Id == Family.Me.Id;

    public List<Choice> Roles { get; private set; } = [];

    public IActionResult OnGet()
    {
        if (Id is null)
        {
            if (!Family.IsAdmin)
            {
                return RedirectToPage("/Family/Circle/Index");
            }

            Color = Palette.Next(Family.Members.Select(m => m.Color));
        }
        else if (Family.Member(Id) is { } m)
        {
            if (!Family.IsAdmin && m.Id != Family.Me.Id)
            {
                return RedirectToPage("/Family/Circle/Index");
            }

            (Name, Color, Role, Birthday) = (m.Name, m.Color, m.Role.ToString(), m.Birthday is { } b ? Dates.Iso(b) : null);
        }
        else
        {
            return NotFound();
        }

        Show();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var birthday = Day(Birthday, nameof(Birthday));
        if (!ModelState.IsValid)
        {
            Show();
            return Page();
        }

        // who may not choose the role does not send one
        var role = Family.IsAdmin ? Enum.TryParse<MemberRole>(Role, out var r) ? r : 0 : Family.Member(Id)?.Role ?? 0;
        var input = new MemberInput(Name, Color, role, birthday);
        var saved = Id is { } id ? await circles.UpdateMemberAsync(Family, id, input, HttpContext.RequestAborted) : await circles.AddMemberAsync(Family, input, HttpContext.RequestAborted);
        return saved.Problem is { } problem ? await RefusedAsync(problem) : RedirectToPage("/Family/Circle/Index");
    }

    public async Task<IActionResult> OnPostDeleteAsync()
    {
        var leaves = Id == Family.Me.Id;
        return After(Id is { } id ? await circles.RemoveMemberAsync(Family, id, HttpContext.RequestAborted) : Problems.Missing, RedirectToPage(leaves ? "/Family/Home" : "/Family/Circle/Index"));
    }

    protected override Task ShowAsync()
    {
        Show();
        return Task.CompletedTask;
    }

    private void Show()
    {
        Member = Family.Member(Id);
        // an administrator signs in, so somebody without an account cannot be one
        Roles = [.. Enum.GetValues<MemberRole>().Where(r => r != MemberRole.Admin || Member?.PersonId is not null).Select(r => new Choice(r.ToString(), FamilyText.RoleName(r), Text.T("Role." + r + ".Hint")))];
    }
}
