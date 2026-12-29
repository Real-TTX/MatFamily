using MatFamily.Data;
using MatFamily.Services;

namespace MatFamily.Pages.Board;

public sealed class IndexModel(BoardService board) : FamilyPageModel
{
    public List<Post> Posts { get; private set; } = [];

    public bool More { get; private set; }

    public bool IsFirst { get; private set; }

    public async Task OnGetAsync(long? before)
    {
        IsFirst = before is null;
        (Posts, More) = await board.PageAsync(Family, before, ct: HttpContext.RequestAborted);
    }
}
