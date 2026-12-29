using System.Text.Json;
using System.Text.Json.Serialization;
using MatFamily.Localization;

namespace MatFamily.Services;

/// <summary>One menu of the menus a shell shows for the page (MatDesign docs/PLATFORM.md "The menus of the window in front").</summary>
public sealed record AppMenu(string Label, IReadOnlyList<AppMenuItem> Items);

/// <summary>
/// An entry: a link (<see cref="Href"/>, a path of MatFamily), a command (<see cref="Command"/>: the element with that <c>data-app-command</c> is clicked), a submenu
/// (<see cref="Items"/>) or a line.
/// </summary>
public sealed record AppMenuItem(string? Label = null, string? Href = null, string? Command = null, bool Separator = false, IReadOnlyList<AppMenuItem>? Items = null)
{
    public static AppMenuItem Line { get; } = new(Separator: true);
}

/// <summary>
/// The menus of MatFamily in a shell's bar (MatOS shows them in its status bar while MatFamily's window is in front, like the menu bar of a Mac): MatFamily (the settings, the
/// administration), File (what can be made new) and Go (the areas of the circle). <c>_Layout</c> writes them into <c>&lt;template data-app-menu&gt;</c>; matui.js gives them
/// to the shell, and MatPlatform's <c>MatAppMenuTagHelper</c> names the shells (<c>data-app-shell</c> from <c>MAT_FRAME_ANCESTORS</c>).
/// </summary>
public static class AppMenus
{
    private static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingDefault,
    };

    public static IReadOnlyList<AppMenu> For(bool admin)
    {
        var app = new List<AppMenuItem>
        {
            new(Text.T("Settings.Title"), "/Account"),
            new(Text.T("Notifications.Title"), "/Account/Notifications"),
            new(Text.T("Feed.Title"), "/Account/Feed"),
        };
        if (admin)
        {
            app.Add(AppMenuItem.Line);
            app.Add(new AppMenuItem(Text.T("Admin.Title"), "/Admin/Users"));
        }

        return
        [
            new AppMenu(Ui.AppName, app),
            new AppMenu(Text.T("AppMenu.File"),
            [
                new(Text.T("Calendar.New"), "/Calendar/Edit"),
                new(Text.T("Lists.New"), "/Lists/Edit"),
                new(Text.T("Meals.New"), "/Meals/Edit"),
                new(Text.T("Recipes.New"), "/Recipes/Edit"),
                new(Text.T("Board.New"), "/Board/New"),
            ]),
            new AppMenu(Text.T("AppMenu.Go"),
            [
                new(Text.T("Home.Title"), "/Home"),
                new(Text.T("Calendar.Title"), "/Calendar"),
                new(Text.T("Lists.Title"), "/Lists"),
                new(Text.T("Meals.Title"), "/Meals"),
                new(Text.T("Recipes.Title"), "/Recipes"),
                new(Text.T("Board.Title"), "/Board"),
                new(Text.T("Circle.Title"), "/Circle"),
            ]),
        ];
    }

    /// <summary>
    /// The JSON of the template: <c>{"menus": [...]}</c>. The default encoder writes <c>&lt;</c>, <c>&gt;</c> and <c>&amp;</c> as <c><</c> and so on, so a text
    /// can never close the template.
    /// </summary>
    public static string ToJson(IReadOnlyList<AppMenu> menus) => JsonSerializer.Serialize(new { menus }, Json);
}
