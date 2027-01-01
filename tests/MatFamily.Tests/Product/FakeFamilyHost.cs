using MatFamily.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace MatFamily.Tests.Product;

/// <summary>
/// A host of MatFamily for the product's own tests (MatDesign docs/PRODUCT-MODULES.md section 1a: the product's tests run against a fake <see cref="IFamilyHost"/>):
/// whoever <see cref="Actor"/> says acts, the people are a dictionary, the database is the one given.
/// </summary>
public sealed class FakeFamilyHost(string connectionString) : IFamilyHost
{
    public FamilyActor? Actor { get; set; }

    public string BasePath { get; set; } = "/";

    public string Layout { get; set; } = "_Layout";

    public string? SettingsUrl { get; set; } = "/Account";

    public string ConnectionString { get; } = connectionString;

    public TimeProvider Clock { get; set; } = TimeProvider.System;

    public string? PublicUrl { get; set; }

    public Dictionary<long, FamilyPerson> People { get; } = [];

    /// <summary>False: the host has switched MatFamily off.</summary>
    public bool Open { get; set; } = true;

    public Task<bool> IsOpenAsync(CancellationToken ct = default) => Task.FromResult(Open);

    public Task<string?> PublicUrlAsync(CancellationToken ct = default) => Task.FromResult(PublicUrl);

    public Task<string?> ContactAsync(CancellationToken ct = default) => Task.FromResult<string?>("admin@example.com");

    public Task<IReadOnlyList<FamilyPerson>> PeopleAsync(IReadOnlyCollection<long> ids, CancellationToken ct = default)
        => Task.FromResult<IReadOnlyList<FamilyPerson>>([.. ids.Where(People.ContainsKey).Select(id => People[id])]);

    public Task<FamilyLookup> FindPersonAsync(string text, CancellationToken ct = default)
        => Task.FromResult(new FamilyLookup(People.Values.FirstOrDefault(p => p.IsActive && string.Equals(p.Email, text.Trim(), StringComparison.OrdinalIgnoreCase))));

    /// <summary>Acts as this person in a browser.</summary>
    public FakeFamilyHost As(long personId, string? name = null, bool admin = false)
    {
        Actor = new FamilyActor(personId, name ?? People.GetValueOrDefault(personId)?.DisplayName ?? "Test", admin, FamilyChannel.Browser, null, null, "en", "Europe/Berlin");
        return this;
    }
}

/// <summary>MatFamily.Web alone on a database of its own (created on the server of <c>MATFAMILY_TEST_DB</c>, dropped at the end), with a <see cref="FakeFamilyHost"/>.</summary>
public sealed class ProductHost : IAsyncDisposable
{
    private ProductHost(string database, string connection)
    {
        Database = database;
        Host = new FakeFamilyHost(connection);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(Host);
        services.AddScoped<IFamilyHost>(sp => sp.GetRequiredService<FakeFamilyHost>());
        services.AddMatFamilyWeb();
        Services = services.BuildServiceProvider();
    }

    public string Database { get; }

    public FakeFamilyHost Host { get; }

    public ServiceProvider Services { get; }

    /// <summary>A new empty database and the product's services on it (not migrated: <see cref="MatFamilyWeb.MigrateMatFamilyAsync"/> does that).</summary>
    public static async Task<ProductHost> CreateAsync(string prefix = "matfamily_p_")
    {
        var database = prefix + Guid.NewGuid().ToString("N")[..12];
        await TestDb.CreateAsync(database);
        return new ProductHost(database, TestDb.ConnectionTo(database));
    }

    /// <summary>The product's services on a database that exists (dropped at the end too).</summary>
    public static ProductHost Attach(string database) => new(database, TestDb.ConnectionTo(database));

    public async Task<T> WithAsync<T>(Func<IServiceProvider, Task<T>> work)
    {
        await using var scope = Services.CreateAsyncScope();
        return await work(scope.ServiceProvider);
    }

    public async ValueTask DisposeAsync()
    {
        await Services.DisposeAsync();
        await TestDb.DropAsync(Database);
    }
}

/// <summary>Databases of their own on the server of <c>MATFAMILY_TEST_DB</c>.</summary>
public static class TestDb
{
    public static string ConnectionTo(string database)
        => new NpgsqlConnectionStringBuilder(Platform.TestDatabase.AdminConnectionString!) { Database = database, Pooling = false }.ConnectionString;

    public static async Task CreateAsync(string database)
    {
        await using var admin = new NpgsqlConnection(Platform.TestDatabase.AdminConnectionString);
        await admin.OpenAsync();
        await using var create = new NpgsqlCommand($"CREATE DATABASE \"{database}\"", admin);
        await create.ExecuteNonQueryAsync();
    }

    public static async Task DropAsync(string database)
    {
        NpgsqlConnection.ClearAllPools();
        await using var admin = new NpgsqlConnection(Platform.TestDatabase.AdminConnectionString);
        await admin.OpenAsync();
        await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{database}\" WITH (FORCE)", admin);
        await drop.ExecuteNonQueryAsync();
    }

    public static async Task<List<string>> RowsAsync(string connection, string sql)
    {
        await using var c = new NpgsqlConnection(connection);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, c);
        await using var reader = await cmd.ExecuteReaderAsync();
        var rows = new List<string>();
        while (await reader.ReadAsync())
        {
            rows.Add(string.Join(" | ", Enumerable.Range(0, reader.FieldCount).Select(i => reader.IsDBNull(i) ? "∅" : Convert.ToString(reader.GetValue(i), System.Globalization.CultureInfo.InvariantCulture))));
        }

        return rows;
    }

    public static async Task<object?> ScalarAsync(string connection, string sql)
    {
        await using var c = new NpgsqlConnection(connection);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, c);
        return await cmd.ExecuteScalarAsync();
    }

    public static async Task ExecuteAsync(string connection, string sql)
    {
        await using var c = new NpgsqlConnection(connection);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, c);
        await cmd.ExecuteNonQueryAsync();
    }
}
