using MatFamily.Localization;
using MatFamily.Services;
using Microsoft.AspNetCore.Mvc;

namespace MatFamily.Pages.Recipes;

[RequestSizeLimit(Api.AppsApi.MaxUpload)]
[RequestFormLimits(MultipartBodyLengthLimit = Api.AppsApi.MaxUpload)]
public sealed class EditModel(KitchenService kitchen) : FamilyPageModel
{
    [BindProperty(SupportsGet = true)] public long? Id { get; set; }

    [BindProperty] public string? Name { get; set; }

    [BindProperty] public int? Servings { get; set; } = 4;

    [BindProperty] public int? Minutes { get; set; }

    [BindProperty] public string? Ingredients { get; set; }

    [BindProperty] public string? Steps { get; set; }

    [BindProperty] public string? SourceUrl { get; set; }

    [BindProperty] public IFormFile? Photos { get; set; }

    [BindProperty] public bool RemovePhoto { get; set; }

    public long? PhotoId { get; private set; }

    public bool CanDelete { get; private set; }

    public string BackUrl => Id is { } id ? Url.Page("/Family/Recipes/View", new { id })! : Url.Page("/Family/Recipes/Index")!;

    public async Task<IActionResult> OnGetAsync()
    {
        if (!Family.CanEdit)
        {
            return RedirectToPage("/Family/Recipes/Index");
        }

        if (Id is { } id)
        {
            if (await kitchen.FindAsync(Family, id, HttpContext.RequestAborted) is not { } r)
            {
                return NotFound();
            }

            (Name, Servings, Minutes, Ingredients, Steps, SourceUrl) = (r.Name, r.Servings, r.Minutes, r.Ingredients, r.Steps, r.SourceUrl);
        }

        await ShowAsync();
        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!ModelState.IsValid)
        {
            await ShowAsync();
            return Page();
        }

        // the star is set on the recipe's page: here it stays as it is
        var favorite = Id is { } known && (await kitchen.FindAsync(Family, known, HttpContext.RequestAborted))?.IsFavorite == true;
        var photo = Photos is null ? null : (await PhotoService.ReadAsync([Photos], HttpContext.RequestAborted)).FirstOrDefault();
        var saved = await kitchen.SaveAsync(Family, Id, new RecipeInput(Name, Ingredients, Steps, Servings ?? 4, Minutes, SourceUrl, favorite), photo, RemovePhoto, HttpContext.RequestAborted);
        return saved.Problem is { } problem ? await RefusedAsync(problem) : RedirectToPage("/Family/Recipes/View", new { id = saved.Value!.Id });
    }

    public async Task<IActionResult> OnPostDeleteAsync()
        => After(Id is { } id ? await kitchen.DeleteAsync(Family, id, HttpContext.RequestAborted) : Problems.Missing, RedirectToPage("/Family/Recipes/Index"), Text.T("Recipes.Deleted"));

    protected override async Task ShowAsync()
    {
        if (Id is { } id && await kitchen.FindAsync(Family, id, HttpContext.RequestAborted) is { } r)
        {
            PhotoId = r.PhotoId;
            CanDelete = Family.CanDelete(r);
        }
    }
}
