using MatFamily.Data;
using MatFamily.Services;
using MatFamily.Services.Notifications;
using Microsoft.AspNetCore.Mvc;

namespace MatFamily.Pages.Board;

/// <summary>A post with its comments. Guests may write one too.</summary>
public sealed class PostModel(BoardService board, NotificationService news) : FamilyPageModel
{
    [BindProperty(SupportsGet = true)] public long Id { get; set; }

    public Post Post { get; private set; } = null!;

    public async Task<IActionResult> OnGetAsync()
    {
        if (await board.FindAsync(Family, Id, HttpContext.RequestAborted) is not { } post)
        {
            return NotFound();
        }

        Post = post;
        return Page();
    }

    public async Task<IActionResult> OnPostCommentAsync(string? text)
    {
        var added = await board.CommentAsync(Family, Id, text, HttpContext.RequestAborted);
        if (added.Value is { } comment)
        {
            _ = news.CommentedAsync(Family.CircleId, comment.Id);
        }

        return After(added.Problem, RedirectToPage("/Family/Board/Post", new { id = Id }));
    }

    public async Task<IActionResult> OnPostDeleteCommentAsync(long comment)
        => After(await board.DeleteCommentAsync(Family, comment, HttpContext.RequestAborted), RedirectToPage("/Family/Board/Post", new { id = Id }));

    public async Task<IActionResult> OnPostLikeAsync(bool on, string? returnUrl)
        => After((await board.LikeAsync(Family, Id, on, HttpContext.RequestAborted)).Problem, Back(returnUrl, Url.Page("/Family/Board/Post", new { id = Id })!));

    public async Task<IActionResult> OnPostDeleteAsync()
        => After(await board.DeleteAsync(Family, Id, HttpContext.RequestAborted), RedirectToPage("/Family/Board/Index"), Localization.Text.T("Board.Deleted"));
}
