using MatFamily.Services;

namespace MatFamily.Pages.Lists;

public sealed class IndexModel(ListService lists) : FamilyPageModel
{
    public List<ListInfo> Lists { get; private set; } = [];

    public async Task OnGetAsync() => Lists = await lists.ListsAsync(Family, HttpContext.RequestAborted);
}
