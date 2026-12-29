using System.Text;

namespace MatFamily.Services;

/// <summary>The two icon sprites (the toolkit's and MatFamily's own, from MatFamily.Web), which must be in the page for <c>&lt;use href="#..."&gt;</c>.</summary>
public sealed class Assets
{
    public Assets(IWebHostEnvironment env)
    {
        MatUiSprite = Read(env, "matui/matui-icons.svg");
        Sprite = MatUiSprite + Hosting.FamilyAssets.AppIcons;
        IconNames = System.Text.RegularExpressions.Regex.Matches(Sprite, "id=\"mat-i-([a-z0-9-]+)\"").Select(m => m.Groups[1].Value).ToHashSet();
    }

    /// <summary>Both sprites (the pages without MatFamily's shell: sign-in, registration).</summary>
    public string Sprite { get; }

    /// <summary>MatUi's sprite only: the layout of the menu, whose pages get MatFamily's icons with _MatFamilyShell.</summary>
    public string MatUiSprite { get; }

    public IReadOnlySet<string> IconNames { get; }

    private static string Read(IWebHostEnvironment env, string path)
    {
        var file = env.WebRootFileProvider.GetFileInfo(path);
        if (!file.Exists)
        {
            return string.Empty;
        }

        using var reader = new StreamReader(file.CreateReadStream(), Encoding.UTF8);
        return reader.ReadToEnd();
    }
}
