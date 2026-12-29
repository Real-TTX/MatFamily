using System.Text.Json;
using MatFamily.Services;

namespace MatFamily.Tests;

/// <summary>
/// The menus of MatFamily in a shell's bar (MatDesign docs/PLATFORM.md "The menus of the window in front"): the JSON of the template cannot close it, and the layout writes
/// the menus.
/// </summary>
public sealed class AppMenuTests
{
    private static string Layout()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "MatFamily.slnx")))
        {
            dir = dir.Parent;
        }

        return File.ReadAllText(Path.Combine(dir!.FullName, "src", "MatFamily", "Pages", "Shared", "_Layout.cshtml"));
    }

    [Fact]
    public void A_name_can_never_close_the_template()
    {
        var json = AppMenus.ToJson([new AppMenu("Go", [new AppMenuItem("Lists", Items: [new AppMenuItem("</template><script>alert(1)</script> & co", "/Lists/View?id=7")])])]);
        Assert.DoesNotContain("<", json, StringComparison.Ordinal);
        Assert.DoesNotContain("&", json, StringComparison.Ordinal);
        using var doc = JsonDocument.Parse(json);
        var item = doc.RootElement.GetProperty("menus")[0].GetProperty("items")[0].GetProperty("items")[0];
        Assert.Equal("</template><script>alert(1)</script> & co", item.GetProperty("label").GetString());
        Assert.Equal("/Lists/View?id=7", item.GetProperty("href").GetString());
        Assert.False(item.TryGetProperty("separator", out _));
    }

    [Fact]
    public void The_layout_writes_the_menus()
        => Assert.Contains("<template data-app-menu>@Html.Raw(AppMenus.ToJson(AppMenus.For(Me.IsAdmin)))</template>", Layout(), StringComparison.Ordinal);
}
