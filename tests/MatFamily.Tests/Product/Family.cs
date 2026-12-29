using MatFamily.Data;
using MatFamily.Hosting;
using MatFamily.Services;
using Microsoft.Extensions.DependencyInjection;

namespace MatFamily.Tests.Product;

/// <summary>
/// One database for the tests of the business layer. Every test makes a family of its own (<see cref="NewAsync"/>): a circle belongs to its members alone, so the tests do not
/// see each other.
/// </summary>
public sealed class FamilyDb : IAsyncLifetime
{
    private static long _person = 1000;

    public ProductHost Product { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        if (Platform.TestDatabase.AdminConnectionString is null)
        {
            return; // every test here is skipped
        }

        Product = await ProductHost.CreateAsync();
        await Product.Services.MigrateMatFamilyAsync();
    }

    public async Task DisposeAsync()
    {
        if (Product is not null)
        {
            await Product.DisposeAsync();
        }
    }

    /// <summary>A circle "Home" with its administrator.</summary>
    public async Task<Family> NewAsync()
    {
        var family = new Family(this);
        family.Anna = await family.PersonAsync("Anna");
        family.CircleId = await family.AsAsync(family.Anna, async s => (await s.GetRequiredService<CircleService>().CreateAsync("Home", null)).Value!.Id);
        return family;
    }

    public static long NextPerson() => Interlocked.Increment(ref _person);
}

/// <summary>A family of a test: who is in it, and work done as one of them.</summary>
public sealed class Family(FamilyDb db)
{
    public long Anna { get; set; }

    public long CircleId { get; set; }

    public FamilyDb Db => db;

    /// <summary>A person with an account (not in the circle yet).</summary>
    public async Task<long> PersonAsync(string name)
    {
        var id = FamilyDb.NextPerson();
        var person = new FamilyPerson(id, name, $"{name.ToLowerInvariant()}{id}@example.com", true);
        db.Product.Host.People[id] = person;
        await db.Product.WithAsync(async s => await s.GetRequiredService<PeopleService>().EnsureAsync(person));
        return id;
    }

    /// <summary>A person who joined the circle with this role.</summary>
    public async Task<long> JoinedAsync(string name, MemberRole role)
    {
        var id = await PersonAsync(name);
        var token = await DoAsync(Anna, async (s, f) => (await s.GetRequiredService<CircleService>().InviteAsync(f, role, null)).Value!.Token);
        await AsAsync(id, async s => (await s.GetRequiredService<CircleService>().JoinAsync(token)).Problem is null);
        return id;
    }

    /// <summary>Work as this person in a scope of its own, as a request does it.</summary>
    public Task<T> AsAsync<T>(long person, Func<IServiceProvider, Task<T>> work)
    {
        db.Product.Host.As(person);
        return db.Product.WithAsync(work);
    }

    /// <summary>Work as this person in the circle of the test.</summary>
    public Task<T> DoAsync<T>(long person, Func<IServiceProvider, FamilyContext, Task<T>> work)
        => AsAsync(person, async s => await work(s, await s.GetRequiredService<CircleService>().ContextAsync(CircleId) ?? throw new InvalidOperationException("Not a member.")));

    public Task<T> DoAsync<TService, T>(long person, Func<TService, FamilyContext, Task<T>> work)
        where TService : notnull
        => DoAsync(person, (s, f) => work(s.GetRequiredService<TService>(), f));
}
