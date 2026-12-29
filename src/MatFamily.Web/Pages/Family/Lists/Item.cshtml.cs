using System.Globalization;
using MatFamily.Controls;
using MatFamily.Data;
using MatFamily.Domain.Calendar;
using MatFamily.Domain.Shopping;
using MatFamily.Localization;
using MatFamily.Services;
using Microsoft.AspNetCore.Mvc;

namespace MatFamily.Pages.Lists;

/// <summary>An entry of a list: of a shopping list how much and where it stands, of the others who does it, when and how often.</summary>
public sealed class ItemModel(ListService lists) : FamilyPageModel
{
    [BindProperty(SupportsGet = true)] public long Id { get; set; }

    [BindProperty(SupportsGet = true)] public string? ReturnUrl { get; set; }

    [BindProperty] public string? Text { get; set; }

    [BindProperty] public string? Quantity { get; set; }

    [BindProperty] public string? Aisle { get; set; }

    [BindProperty] public string? Notes { get; set; }

    [BindProperty] public string? AssigneeId { get; set; }

    [BindProperty] public string? DueDate { get; set; }

    [BindProperty] public string? DueTime { get; set; }

    [BindProperty] public string? Repeats { get; set; }

    public ListItem Item { get; private set; } = null!;

    public bool IsShopping => Item.List!.Kind == ListKind.Shopping;

    public bool CanDelete => Family.CanEdit && (IsShopping || Family.CanDelete(Item));

    public List<Choice> AisleChoices { get; } = [.. Aisles.InOrder.Select(a => new Choice(((int)a).ToString(CultureInfo.InvariantCulture), FamilyText.AisleName(a)))];

    public List<Choice> People { get; private set; } = [];

    public List<Choice> RepeatChoices { get; private set; } = [];

    public string BackUrl => Url.IsLocalUrl(ReturnUrl) ? ReturnUrl! : Url.Page("/Family/Lists/View", new { id = Item.ListId })!;

    public async Task<IActionResult> OnGetAsync()
    {
        if (await lists.FindItemAsync(Family, Id, HttpContext.RequestAborted) is not { } i)
        {
            return NotFound();
        }

        (Text, Quantity, Aisle, Notes) = (i.Text, i.Quantity, i.Aisle.ToString(CultureInfo.InvariantCulture), i.Notes);
        AssigneeId = i.AssigneeId?.ToString(CultureInfo.InvariantCulture);
        DueDate = i.DueDate is { } day ? Dates.Iso(day) : null;
        DueTime = i.DueTime is { } time ? Dates.Time(time) : null;
        Repeats = i.Rule;
        await ShowAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (await lists.FindItemAsync(Family, Id, HttpContext.RequestAborted) is not { } i)
        {
            return NotFound();
        }

        // what the page does not show for this kind of list stays as it is
        var shopping = i.List!.Kind == ListKind.Shopping;
        var input = new ItemInput(Text, Quantity, shopping && int.TryParse(Aisle, CultureInfo.InvariantCulture, out var a) && Enum.IsDefined((Aisle)a) ? (Aisle)a : null, Notes,
            long.TryParse(AssigneeId, CultureInfo.InvariantCulture, out var who) ? who : null, Day(DueDate, nameof(DueDate)), Time(DueTime, nameof(DueTime)), Repeat.Parse(Repeats));
        if (!ModelState.IsValid)
        {
            await ShowAsync();
            return Page();
        }

        var saved = await lists.UpdateItemAsync(Family, Id, input, HttpContext.RequestAborted);
        return saved.Problem is { } problem ? await RefusedAsync(problem) : Back(ReturnUrl, Url.Page("/Family/Lists/View", new { id = i.ListId })!);
    }

    public async Task<IActionResult> OnPostDeleteAsync()
    {
        var list = (await lists.FindItemAsync(Family, Id, HttpContext.RequestAborted))?.ListId;
        return After(await lists.DeleteItemAsync(Family, Id, HttpContext.RequestAborted), Back(ReturnUrl, Url.Page("/Family/Lists/View", new { id = list })!));
    }

    protected override async Task ShowAsync()
    {
        Item = (await lists.FindItemAsync(Family, Id, HttpContext.RequestAborted))!;
        People = [new(string.Empty, Localization.Text.T("Lists.Nobody")), .. Family.Members.Select(m => new Choice(m.Id.ToString(CultureInfo.InvariantCulture), m.Name, null, m.Color))];
        var simple = new (RepeatUnit Unit, int Every)[] { (RepeatUnit.Day, 1), (RepeatUnit.Week, 1), (RepeatUnit.Week, 2), (RepeatUnit.Month, 1), (RepeatUnit.Month, 3), (RepeatUnit.Year, 1) };
        RepeatChoices = [new(string.Empty, Localization.Text.T("Repeat.None")), .. simple.Select(r => new Repeat(r.Unit, r.Every)).Select(r => new Choice(r.ToRule(), RepeatText.Of(r, null)))];

        // a rule another app made that is not among them stays choosable
        if (Repeat.Parse(Item.Rule) is { } own && RepeatChoices.All(c => c.Value != Item.Rule))
        {
            RepeatChoices.Add(new Choice(Item.Rule!, RepeatText.Of(own, Item.RuleStart ?? Item.DueDate)));
        }
    }
}
