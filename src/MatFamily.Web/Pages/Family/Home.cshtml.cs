using MatFamily.Services;

namespace MatFamily.Pages;

/// <summary>What matters today: events, tasks, the meal, the lists, what is new on the board.</summary>
public sealed class HomePageModel(HomeService home) : FamilyPageModel
{
    public HomeModel Data { get; private set; } = null!;

    public async Task OnGetAsync() => Data = await home.GetAsync(Family, Today, HttpContext.RequestAborted);
}
