using MatFamily.Data;
using MatFamily.Services;
using MatFamily.Services.Notifications;
using MatFamily.Tests.Platform;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace MatFamily.Tests.Product;

/// <summary>What goes to a browser, and when.</summary>
public sealed class NotificationTests(FamilyDb db) : IClassFixture<FamilyDb>
{
    private static readonly DateOnly Day = new(2027, 3, 10);

    /// <summary>17:00 in Berlin, an hour before the event.</summary>
    private static readonly DateTime Reminder = new(2027, 3, 10, 16, 0, 0, DateTimeKind.Utc);

    /// <summary>The address of a browser is all it takes to send to it, so no log may hold it.</summary>
    [DbFact]
    public async Task The_address_of_a_device_is_in_no_log()
    {
        var f = await db.NewAsync();
        var push = await PushCatcher.NewAsync(f);
        await push.DeviceAsync(f, f.Anna);
        await EventAsync(f);
        var (person, message) = Assert.Single(await push.RunAsync(Reminder));
        Assert.Equal((f.Anna, "Swimming"), (person, (string)message["title"]!));
        Assert.NotEmpty(push.Log);
        Assert.DoesNotContain(push.Log, line => line.Contains("fcm.googleapis.com", StringComparison.Ordinal));
    }

    [DbFact]
    public async Task While_the_host_has_switched_MatFamily_off_nobody_hears_of_it()
    {
        var f = await db.NewAsync();
        var push = await PushCatcher.NewAsync(f);
        await push.DeviceAsync(f, f.Anna);
        await EventAsync(f);
        db.Product.Host.Open = false;
        try
        {
            Assert.Empty(await push.RunAsync(Reminder));
        }
        finally
        {
            db.Product.Host.Open = true;
        }

        Assert.Single(await push.RunAsync(Reminder.AddMinutes(1)));
    }

    /// <summary>Somebody signs in where somebody else got notifications: the browser ends them, and only its own.</summary>
    [DbFact]
    public async Task A_browser_ends_its_notifications_whoever_is_signed_in()
    {
        var f = await db.NewAsync();
        var ben = await f.JoinedAsync("Ben", MemberRole.Admin);
        var (mine, other) = ($"https://push.example.com/{Guid.NewGuid():N}", $"https://push.example.com/{Guid.NewGuid():N}");
        await f.AsAsync(f.Anna, async s =>
        {
            var data = s.GetRequiredService<MatFamilyDb>();
            data.PushDevices.AddRange(
                new PushDevice { UserId = f.Anna, Endpoint = mine, P256dh = "k", Auth = "a", Name = "Firefox" },
                new PushDevice { UserId = f.Anna, Endpoint = other, P256dh = "k", Auth = "a", Name = "Phone" });
            return await data.SaveChangesAsync();
        });
        Assert.Equal(1, await f.AsAsync(ben, s => s.GetRequiredService<PushService>().UnsubscribeAsync(mine)));
        Assert.Equal(0, await f.AsAsync(ben, s => s.GetRequiredService<PushService>().UnsubscribeAsync(mine)));
        Assert.Equal([other], await f.AsAsync(f.Anna, s => s.GetRequiredService<MatFamilyDb>().PushDevices.Where(p => p.UserId == f.Anna).Select(p => p.Endpoint).ToListAsync()));
    }

    private static async Task EventAsync(Family f)
        => Assert.Null((await f.DoAsync<CalendarService, Outcome<Data.CalendarEvent>>(f.Anna, (s, c) => s.CreateAsync(c, new EventInput("Swimming", Day, new TimeOnly(18, 0), null, null, null, null, null, false, 60, [])))).Problem);
}
