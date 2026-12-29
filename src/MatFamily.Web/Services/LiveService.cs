using System.Collections.Concurrent;
using System.Threading.Channels;
using MatFamily.Data;
using Microsoft.EntityFrameworkCore;

namespace MatFamily.Services;

/// <summary>
/// The open windows and apps of each person (Server-Sent Events): after every save in a circle (<see cref="MatFamilyDb"/>) those of its members hear "changed" and look
/// again. Who made the change (the tab of the header <see cref="TabHeader"/>, the device of the API for apps) is not told. One instance of the app: kept in memory.
/// </summary>
public sealed class LiveService(IServiceScopeFactory scopes, ILogger<LiveService> logger)
{
    public const string TabHeader = "X-MatFamily-Tab";

    /// <summary>The tab name of the stream of a device of the API for apps.</summary>
    public const string AppTabPrefix = "app:";

    private readonly ConcurrentDictionary<long, ConcurrentDictionary<Guid, (string Tab, Channel<string> Channel)>> windows = new();

    /// <summary>A window opens its stream; it reads what is written to the channel until it goes.</summary>
    public (Guid Id, ChannelReader<string> Reader) Open(long personId, string tab)
    {
        var channel = Channel.CreateBounded<string>(new BoundedChannelOptions(20) { FullMode = BoundedChannelFullMode.DropOldest, SingleReader = true });
        var id = Guid.NewGuid();
        windows.GetOrAdd(personId, _ => new()).TryAdd(id, (tab, channel));
        return (id, channel.Reader);
    }

    public void Close(long personId, Guid id)
    {
        if (windows.TryGetValue(personId, out var mine) && mine.TryRemove(id, out var w))
        {
            w.Channel.Writer.TryComplete();
        }
    }

    public int Count => windows.Values.Sum(w => w.Count);

    /// <summary>Tells the windows and apps of the people of these circles.</summary>
    public async Task ChangedAsync(IReadOnlyCollection<long> circles, string? exceptTab)
    {
        try
        {
            using var scope = scopes.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<MatFamilyDb>();
            var people = await db.Members.IgnoreQueryFilters().AsNoTracking().Where(m => circles.Contains(m.CircleId) && m.PersonId != null).Select(m => m.PersonId!.Value).Distinct().ToListAsync();
            foreach (var person in people)
            {
                foreach (var (_, w) in windows.GetValueOrDefault(person) ?? [])
                {
                    if (string.IsNullOrEmpty(exceptTab) || w.Tab != exceptTab)
                    {
                        w.Channel.Writer.TryWrite("event: changed\ndata: {}\n\n");
                    }
                }
            }
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "The open windows could not be told about a change.");
        }
    }
}
