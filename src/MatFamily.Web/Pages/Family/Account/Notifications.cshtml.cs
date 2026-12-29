using MatFamily.Data;
using MatFamily.Localization;
using MatFamily.Services;
using Microsoft.AspNetCore.Mvc;

namespace MatFamily.Pages.Account;

/// <summary>
/// The notifications: this device on or off (push.js asks the browser and subscribes), what they are about, and the devices that receive them. The messages are sent by
/// <see cref="Services.Notifications.NotificationService"/>.
/// </summary>
public sealed class NotificationsModel(PeopleService people) : AppPageModel
{
    [BindProperty] public bool Reminders { get; set; }

    [BindProperty] public bool Board { get; set; }

    [BindProperty] public bool Digest { get; set; }

    [BindProperty] public string? DigestTime { get; set; }

    public List<PushDevice> Devices { get; private set; } = [];

    public string Zone => Me.TimeZone;

    public async Task OnGetAsync()
    {
        if (await people.FindAsync(UserId, HttpContext.RequestAborted) is { } person)
        {
            (Reminders, Board, Digest) = (person.NotifyReminders, person.NotifyBoard, person.DigestTime is not null);
            DigestTime = Dates.Time(person.DigestTime ?? new TimeOnly(7, 0));
        }

        Devices = await people.DevicesAsync(UserId, HttpContext.RequestAborted);
    }

    public async Task<IActionResult> OnPostAsync()
    {
        var time = Dates.ParseTime(DigestTime);
        if (Digest && time is null)
        {
            ModelState.AddModelError(nameof(DigestTime), Text.T("Problem.Required"));
            Devices = await people.DevicesAsync(UserId, HttpContext.RequestAborted);
            return Page();
        }

        await people.SaveNotifyAsync(UserId, new NotifyInput(Reminders, Board, Digest ? time : null), HttpContext.RequestAborted);
        Flash(Text.T("Common.Saved"));
        return RedirectToPage("/Family/Account/Notifications");
    }

    /// <summary>A device no longer receives anything (the browser keeps its permission; switching on there again subscribes anew).</summary>
    public async Task<IActionResult> OnPostRemoveAsync(long id)
    {
        await people.RemoveDeviceAsync(UserId, id, HttpContext.RequestAborted);
        Flash(Text.T("Notifications.Device.Removed"));
        return RedirectToPage("/Family/Account/Notifications");
    }
}
