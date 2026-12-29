using MatFamily.Localization;
using MatFamily.Services.Apps;

namespace MatFamily.Tests;

public sealed class AppClientTests
{
    [Fact]
    public void The_apps_have_their_names()
    {
        TextCatalog.AddSource(typeof(Program).Assembly);
        Assert.NotEqual(AppDeviceService.ClientName("matfamily-ios"), AppDeviceService.ClientName("matfamily-desktop"));
        Assert.Contains("MatFamily", Languages.In("de", () => AppDeviceService.ClientName("matfamily-ios")));
    }
}
