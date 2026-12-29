using System.Text.Json;
using MatFamily.Pages;
using MatFamily.Services;
using Microsoft.AspNetCore.Mvc;

namespace MatFamily.CloudModule.Pages;

/// <summary>What MatFamily keeps about the person, as a file (Art. 15 and 20 GDPR). MatCloud deletes it, with its page of the app or with the account.</summary>
public sealed class DataModel(PersonDataService data) : AppPageModel
{
    public void OnGet()
    {
    }

    public async Task<IActionResult> OnGetExportAsync()
    {
        var mine = await data.ExportAsync(UserId, HttpContext.RequestAborted);
        var export = new Dictionary<string, object?>
        {
            ["format"] = "MatFamily export 1",
            ["exportedAt"] = DateTime.UtcNow,
            ["account"] = mine.Person is { } p ? new { p.DisplayName, p.Email, p.TimeZone, p.NotifyReminders, p.NotifyBoard, p.DigestTime, p.CreateDate } : null,
        };
        foreach (var (name, value) in mine.Parts)
        {
            export[name] = value;
        }

        return File(JsonSerializer.SerializeToUtf8Bytes(export, PersonDataService.Json), "application/json", $"matfamily-{Dates.Iso(Today)}.json");
    }
}
