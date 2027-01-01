using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using MatFamily.Data;
using MatFamily.Hosting;
using MatFamily.Services;
using MatFamily.Services.Notifications;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MatFamily.Tests.Product;

/// <summary>
/// The notifications on the database of <see cref="FamilyDb"/> with a push service of its own: what would go to a browser is caught and read with the key of the device, as
/// the browser does it (RFC 8291).
/// </summary>
public sealed class PushCatcher : HttpMessageHandler
{
    private readonly ServiceProvider services;
    private readonly System.Collections.Concurrent.ConcurrentQueue<string> log = [];
    private readonly Dictionary<string, (long Person, ECDiffieHellman Key, byte[] Auth)> devices = [];

    private PushCatcher(FamilyDb db)
    {
        var own = new ServiceCollection();
        own.AddLogging(l => l.SetMinimumLevel(LogLevel.Trace).AddProvider(new Lines(log)));
        own.AddSingleton(db.Product.Host);
        own.AddScoped<IFamilyHost>(sp => sp.GetRequiredService<FakeFamilyHost>());
        own.AddMatFamilyWeb();
        own.AddSingleton<LinkGenerator, PageLinks>();
        own.AddHttpClient(PushService.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => this);
        services = own.BuildServiceProvider();
    }

    /// <summary>Nobody has a device at first, also not the people of the tests before: a run is for everybody.</summary>
    public static async Task<PushCatcher> NewAsync(Family f)
    {
        await f.AsAsync(f.Anna, s => s.GetRequiredService<MatFamilyDb>().PushDevices.ExecuteDeleteAsync());
        return new PushCatcher(f.Db);
    }

    /// <summary>Everything that was logged.</summary>
    public IReadOnlyCollection<string> Log => log;

    /// <summary>What was sent since the last look: to whom, and the message.</summary>
    public List<(long Person, JsonNode Message)> Sent { get; } = [];

    /// <summary>A browser of this person that takes notifications.</summary>
    public async Task DeviceAsync(Family f, long person, string language = "en")
    {
        var key = ECDiffieHellman.Create(ECCurve.NamedCurves.nistP256);
        var auth = RandomNumberGenerator.GetBytes(16);
        var endpoint = "https://fcm.googleapis.com/fcm/send/" + Guid.NewGuid().ToString("N");
        devices[endpoint] = (person, key, auth);
        await f.AsAsync(person, async s =>
        {
            var db = s.GetRequiredService<MatFamilyDb>();
            db.PushDevices.Add(new PushDevice { UserId = person, Endpoint = endpoint, P256dh = Base64Url(Point(key.ExportParameters(false))), Auth = Base64Url(auth), Name = "Test", Language = language });
            return await db.SaveChangesAsync();
        });
    }

    /// <summary>One run of the notifications at this moment (UTC); answers what came of it.</summary>
    public async Task<List<(long Person, JsonNode Message)>> RunAsync(DateTime now)
    {
        Sent.Clear();
        await services.GetRequiredService<NotificationService>().RunOnceAsync(now, CancellationToken.None);
        return [.. Sent];
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var (person, key, auth) = devices[request.RequestUri!.ToString()];
        Sent.Add((person, JsonNode.Parse(Read(await request.Content!.ReadAsByteArrayAsync(cancellationToken), key, auth))!));
        return new HttpResponseMessage(HttpStatusCode.Created);
    }

    /// <summary>aes128gcm: salt (16), record size (4), length of the key (1), the key of the sender, one record.</summary>
    private static string Read(byte[] body, ECDiffieHellman mine, byte[] auth)
    {
        var (salt, sender, data) = (body[..16], body[21..(21 + body[20])], body[(21 + body[20])..]);
        using var other = ECDiffieHellman.Create(new ECParameters { Curve = ECCurve.NamedCurves.nistP256, Q = new ECPoint { X = sender[1..33], Y = sender[33..] } });
        var secret = mine.DeriveRawSecretAgreement(other.PublicKey);
        var ikm = HKDF.DeriveKey(HashAlgorithmName.SHA256, secret, 32, auth, [.. "WebPush: info\0"u8, .. Point(mine.ExportParameters(false)), .. sender]);
        var key = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 16, salt, "Content-Encoding: aes128gcm\0"u8.ToArray());
        var nonce = HKDF.DeriveKey(HashAlgorithmName.SHA256, ikm, 12, salt, "Content-Encoding: nonce\0"u8.ToArray());
        var plain = new byte[data.Length - 16];
        using var aes = new AesGcm(key, 16);
        aes.Decrypt(nonce, data[..^16], data[^16..], plain);
        return Encoding.UTF8.GetString(plain).TrimEnd('\0', '\u0002'); // the end of the last record
    }

    private static byte[] Point(ECParameters key) => [4, .. key.Q.X!, .. key.Q.Y!];

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    protected override void Dispose(bool disposing)
    {
        // the client factory disposes its handlers; the keys and the services belong to the test
    }

    private sealed class Lines(System.Collections.Concurrent.ConcurrentQueue<string> log) : ILoggerProvider, ILogger
    {
        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state)
            where TState : notnull
        {
            log.Enqueue(state.ToString()!);
            return null;
        }

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter) => log.Enqueue(formatter(state, exception));

        public void Dispose()
        {
            // nothing to let go of
        }
    }

    /// <summary>The addresses of the pages without the pages: <c>/Family/Home?id=1</c>.</summary>
    private sealed class PageLinks : LinkGenerator
    {
        public override string? GetPathByAddress<TAddress>(
            HttpContext httpContext, TAddress address, RouteValueDictionary values, RouteValueDictionary? ambientValues = null, PathString? pathBase = null, FragmentString fragment = default, LinkOptions? options = null)
            => Path(values);

        public override string? GetPathByAddress<TAddress>(TAddress address, RouteValueDictionary values, PathString pathBase = default, FragmentString fragment = default, LinkOptions? options = null)
            => Path(values);

        public override string? GetUriByAddress<TAddress>(
            HttpContext httpContext, TAddress address, RouteValueDictionary values, RouteValueDictionary? ambientValues = null, string? scheme = null, HostString? host = null, PathString? pathBase = null,
            FragmentString fragment = default, LinkOptions? options = null)
            => Path(values);

        public override string? GetUriByAddress<TAddress>(
            TAddress address, RouteValueDictionary values, string? scheme, HostString host, PathString pathBase = default, FragmentString fragment = default, LinkOptions? options = null)
            => Path(values);

        private static string Path(RouteValueDictionary values)
            => values["page"] + (values.Count > 1 ? "?" + string.Join('&', values.Where(v => v.Key != "page" && v.Value is not null).Select(v => v.Key + "=" + v.Value)) : string.Empty);
    }
}
