using MatFamily.Services;
using MatFamily.Services.Notifications;
using Microsoft.AspNetCore.Mvc;

namespace MatFamily.Pages.Board;

[RequestSizeLimit(Api.AppsApi.MaxUpload)]
[RequestFormLimits(MultipartBodyLengthLimit = Api.AppsApi.MaxUpload)]
public sealed class NewModel(BoardService board, NotificationService news) : FamilyPageModel
{
    [BindProperty] public string? Text { get; set; }

    [BindProperty] public List<IFormFile> Photos { get; set; } = [];

    public IActionResult OnGet() => Family.CanEdit ? Page() : RedirectToPage("/Family/Board/Index");

    public async Task<IActionResult> OnPostAsync()
    {
        var added = await board.AddAsync(Family, Text, await PhotoService.ReadAsync(Photos, HttpContext.RequestAborted), HttpContext.RequestAborted);
        if (added.Problem is { } problem)
        {
            return await RefusedAsync(problem);
        }

        _ = news.PostedAsync(Family.CircleId, added.Value!.Id);
        return RedirectToPage("/Family/Board/Index");
    }
}
