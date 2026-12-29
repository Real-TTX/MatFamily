using MatFamily.Controls;
using MatFamily.Data;
using MatFamily.Localization;
using MatFamily.Services;
using Microsoft.AspNetCore.Mvc;

namespace MatFamily.Pages.Lists;

public sealed class EditModel(ListService lists) : FamilyPageModel
{
    [BindProperty(SupportsGet = true)] public long? Id { get; set; }

    [BindProperty] public string? Name { get; set; }

    [BindProperty] public string Kind { get; set; } = nameof(ListKind.Tasks);

    [BindProperty] public string Color { get; set; } = Palette.Colors[0];

    public bool CanDelete { get; private set; }

    public List<Choice> Kinds { get; } = [.. Enum.GetValues<ListKind>().Select(k => new Choice(k.ToString(), FamilyText.KindName(k), Text.T("ListKind." + k + ".Hint")))];

    public string BackUrl => Id is { } id ? Url.Page("/Family/Lists/View", new { id })! : Url.Page("/Family/Lists/Index")!;

    public async Task<IActionResult> OnGetAsync()
    {
        if (!Family.CanEdit)
        {
            return RedirectToPage("/Family/Lists/Index");
        }

        if (Id is { } id)
        {
            if (await lists.FindAsync(Family, id, HttpContext.RequestAborted) is not { } list)
            {
                return NotFound();
            }

            (Name, Kind, Color) = (list.Name, list.Kind.ToString(), list.Color);
        }
        else
        {
            Color = Palette.Next((await lists.ListsAsync(Family, HttpContext.RequestAborted)).Select(l => l.Color));
        }

        await ShowAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var saved = await lists.SaveListAsync(Family, Id, Name, Enum.TryParse<ListKind>(Kind, out var kind) ? kind : 0, Color, HttpContext.RequestAborted);
        return saved.Problem is { } problem ? await RefusedAsync(problem) : RedirectToPage("/Family/Lists/View", new { id = saved.Value!.Id });
    }

    public async Task<IActionResult> OnPostDeleteAsync()
        => After(Id is { } id ? await lists.DeleteListAsync(Family, id, HttpContext.RequestAborted) : Problems.Missing, RedirectToPage("/Family/Lists/Index"), Text.T("Lists.Deleted"));

    protected override async Task ShowAsync()
        => CanDelete = Id is { } id && await lists.FindAsync(Family, id, HttpContext.RequestAborted) is { } list && Family.CanDelete(list);
}
