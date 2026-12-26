using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;

namespace AbuCleaner.Core;

/// <summary>Gesamturteil aus Download und Upload. Die Antwortzeit zählt nicht mit, wie in der Mac-Fassung.</summary>
public enum NetworkGrade { Weak = 1, Fair, Good, Strong }
public enum NetworkLink { Cable, Wireless, Mobile }

/// <param name="Down">Bit pro Sekunde.</param>
/// <param name="Up">Bit pro Sekunde.</param>
/// <param name="Delay">Millisekunden bis zum Testserver und zurück, ohne Last. <c>null</c> hinter einem Proxy.</param>
/// <param name="Signal">Empfangsstärke in dBm. <c>null</c>, wenn Windows keinen Wert liefert.</param>
public sealed record NetworkReport(double Down, double Up, double? Delay = null, int? Signal = null, NetworkLink Link = NetworkLink.Cable)
{
    public NetworkGrade Grade => (Down / 1e6, Up / 1e6) switch
    {
        ( >= 100, >= 10) => NetworkGrade.Strong,
        ( >= 25, >= 3) => NetworkGrade.Good,
        ( >= 6, >= 1) => NetworkGrade.Fair,
        _ => NetworkGrade.Weak,
    };
    /// <summary>Der Download allein hätte für mehr gereicht.</summary>
    public bool IsHeldBackByUpload => (this with { Up = double.PositiveInfinity }).Grade > Grade;
    public NetworkGrade? SignalGrade => Signal switch { null => null, >= -60 => NetworkGrade.Strong, >= -70 => NetworkGrade.Good, >= -80 => NetworkGrade.Fair, _ => NetworkGrade.Weak };
}

/// <summary>Offline: gar keine Verbindung. Unreachable: verbunden, aber kein Testserver ist zu erreichen. Busy: Der Server nimmt gerade keine weiteren Tests an.</summary>
public enum NetworkFailure { Offline, Unreachable, Busy, Failed }
public sealed class NetworkProblem(NetworkFailure failure, Exception? cause = null) : Exception(failure.ToString(), cause) { public NetworkFailure Failure => failure; }

/// <summary>
/// Windows bringt keinen eigenen Netzwerktest mit. Dieser hier misst mit den Netzwerkfunktionen von Windows und .NET gegen dieselben
/// öffentlichen Testserver von Apple, die auch der Netzwerktest von macOS nutzt. So sind die Werte auf PC und Mac vergleichbar.
/// Mehrere Leitungen laden gleichzeitig, erst herunter, dann hinauf. Hinauf gehen nur Zufallsdaten.
/// </summary>
public sealed class NetworkTest
{
    private const int Portion = 25_000_000;
    /// <summary>Testserver mit seinen Adressen für die erste Antwort, für Download und Upload.</summary>
    public sealed record Site(Uri Server, string Hello, string Down, string Up);
    /// <summary>Apple verlangt TLS 1.3, das kann Windows erst ab Version 11. Windows 10 misst deshalb mit Cloudflares öffentlichem Testserver.</summary>
    public IReadOnlyList<Site> Sites { get; init; } =
    [
        new(new("https://mensura.cdn-apple.com"), "/api/v1/gm/small", "/api/v1/gm/large", "/api/v1/gm/slurp"),
        new(new("https://speed.cloudflare.com"), "/__down?bytes=0", $"/__down?bytes={Portion}", "/__up"),
    ];
    public int Lines { get; init; } = 8;
    /// <summary>Dauer je Richtung. Der Anlauf zählt nicht mit: Verbindungen werden erst nach und nach schnell.</summary>
    public TimeSpan Length { get; init; } = TimeSpan.FromSeconds(5);
    public TimeSpan Warmup { get; init; } = TimeSpan.FromSeconds(1.8);
    /// <summary>So lange darf der Server für die erste Antwort brauchen.</summary>
    public TimeSpan Patience { get; init; } = TimeSpan.FromSeconds(10);
    /// <summary>Kommt so lange kein einziges Byte durch, ist die Verbindung abgerissen.</summary>
    public TimeSpan Silence { get; init; } = TimeSpan.FromSeconds(3);
    public Func<bool> IsOnline { get; init; } = NetworkFacts.IsOnline;

    private Uri? server; private IPEndPoint? direct; private IPAddress? own;

    /// <exception cref="NetworkProblem">Keine Verbindung, Server nicht erreichbar oder Test abgelehnt.</exception>
    public async Task<NetworkReport> Run(CancellationToken cancel = default)
    {
        if (!IsOnline()) throw new NetworkProblem(NetworkFailure.Offline);
        for (var index = 0; ; index++)
            try { return await Run(Sites[index], cancel).ConfigureAwait(false); }
            // Nur wenn sich beide nicht auf eine Verschlüsselung einigen, hilft ein anderer Server.
            catch (NetworkProblem problem) when (index + 1 < Sites.Count && problem.InnerException is HttpRequestException { HttpRequestError: HttpRequestError.SecureConnectionError }) { }
    }

    private async Task<NetworkReport> Run(Site site, CancellationToken cancel)
    {
        server = site.Server; direct = null; own = null;
        using var client = new HttpClient(new SocketsHttpHandler { ConnectCallback = Connect, AllowAutoRedirect = false, UseCookies = false, AutomaticDecompression = DecompressionMethods.None }) { BaseAddress = site.Server, Timeout = Timeout.InfiniteTimeSpan };
        try
        {
            using (var first = CancellationTokenSource.CreateLinkedTokenSource(cancel))
            {
                first.CancelAfter(Patience);
                using var hello = await client.GetAsync(site.Hello, first.Token).ConfigureAwait(false);
                // Eine Anmeldeseite, etwa im Hotel, leitet um.
                if ((int)hello.StatusCode is >= 300 and < 400) throw new NetworkProblem(NetworkFailure.Unreachable);
                Refused.Check(hello);
            }
            var delay = await Delay(cancel).ConfigureAwait(false);
            // Dauer einer kleinen Anfrage auf offener Leitung, auch durch einen Proxy hindurch. Bestimmt, wie groß Uploads sein müssen.
            var trip = double.MaxValue;
            for (var round = 0; round < 2; round++)
            {
                using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancel); wait.CancelAfter(Patience); var clock = Stopwatch.StartNew();
                using var answer = await client.GetAsync(site.Hello, wait.Token).ConfigureAwait(false);
                trip = Math.Min(trip, clock.Elapsed.TotalSeconds);
            }
            var down = await Rate((_, clock, count, stop) => Fetch(client, site.Down, clock, count, stop), TimeSpan.Zero, Lost, cancel).ConfigureAwait(false);
            var sizes = Enumerable.Repeat(1 << 14, Lines).ToArray();
            // Der Download hat gerade noch geklappt, also liegt es nicht am Internet.
            var up = await Rate(async (line, clock, count, stop) => sizes[line] = await Send(client, site.Up, sizes[line], trip, clock, count, stop).ConfigureAwait(false),
                TimeSpan.FromSeconds(1.5), error => IsOnline() ? new(NetworkFailure.Failed, error) : Lost(error), cancel).ConfigureAwait(false);
            var (link, signal) = NetworkFacts.Link(own);
            return new(down, up, delay, signal, link);
        }
        catch (Refused refused) { throw new NetworkProblem(refused.Failure); }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested) { throw Lost(null); }
        catch (Exception error) when (error is HttpRequestException or IOException or SocketException) { throw Lost(error); }
    }
    private NetworkProblem Lost(Exception? error) => new(IsOnline() ? NetworkFailure.Unreachable : NetworkFailure.Offline, error);

    /// <summary>Merkt sich, über welchen Anschluss und zu welcher Adresse es wirklich ging.</summary>
    private async ValueTask<Stream> Connect(SocketsHttpConnectionContext context, CancellationToken cancel)
    {
        var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(context.DnsEndPoint, cancel).ConfigureAwait(false);
            own = (socket.LocalEndPoint as IPEndPoint)?.Address;
            // Hinter einem Proxy wäre es nur die Zeit bis zum Proxy.
            direct = context.DnsEndPoint.Host.Equals(server?.Host, StringComparison.OrdinalIgnoreCase) && socket.RemoteEndPoint is IPEndPoint there ? new(there.Address.IsIPv4MappedToIPv6 ? there.Address.MapToIPv4() : there.Address, there.Port) : null;
            return new NetworkStream(socket, true);
        }
        catch { socket.Dispose(); throw; }
    }

    /// <summary>Mittlerer Wert aus fünf Verbindungsaufbauten: genau einmal hin und zurück, ohne Rechenzeit des Servers.</summary>
    private async Task<double?> Delay(CancellationToken cancel)
    {
        if (direct is not { } goal) return null;
        var times = new List<double>();
        for (var round = 0; round < 5; round++)
        {
            using var socket = new Socket(goal.AddressFamily, SocketType.Stream, ProtocolType.Tcp); using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancel); wait.CancelAfter(2000);
            var clock = Stopwatch.StartNew();
            try { await socket.ConnectAsync(goal, wait.Token).ConfigureAwait(false); times.Add(clock.Elapsed.TotalMilliseconds); }
            catch (Exception error) when (error is SocketException || error is OperationCanceledException && !cancel.IsCancellationRequested) { }
        }
        times.Sort();
        return times.Count < 3 ? null : times[times.Count / 2];
    }

    private sealed class Refused(HttpStatusCode code) : Exception
    {
        public NetworkFailure Failure => code == HttpStatusCode.TooManyRequests ? NetworkFailure.Busy : NetworkFailure.Failed;
        public static void Check(HttpResponseMessage answer) { if (!answer.IsSuccessStatusCode) throw new Refused(answer.StatusCode); }
    }

    /// <summary>Übertragene Daten und wann sie unterwegs waren, in Sekunden seit dem Start.</summary>
    private readonly record struct Piece(int Bytes, double From, double To)
    {
        /// <summary>Anteil, der in den gemessenen Abschnitt fällt.</summary>
        public double Within(double start, double end) => To <= start || From >= end ? 0 : To - From < 1e-6 ? Bytes : Bytes * (Math.Min(To, end) - Math.Max(From, start)) / (To - From);
    }

    /// <summary>Bit pro Sekunde nach dem Anlauf.</summary>
    /// <param name="tail">So lange darf Begonnenes am Ende noch fertig werden, damit es mitzählt.</param>
    private async Task<double> Rate(Func<int, Stopwatch, Action<Piece>, CancellationToken, Task> move, TimeSpan tail, Func<Exception?, NetworkProblem> trouble, CancellationToken cancel)
    {
        var pieces = new ConcurrentQueue<Piece>(); var clock = Stopwatch.StartNew(); Exception? problem = null; Refused? refused = null; var isOver = false; var breaks = 0;
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        async Task Work(int line)
        {
            while (!stop.IsCancellationRequested && !Volatile.Read(ref isOver))
            {
                try { await move(line, clock, pieces.Enqueue, stop.Token).ConfigureAwait(false); }
                catch (Refused error) { Volatile.Write(ref refused, error); return; }
                catch (Exception) when (stop.IsCancellationRequested) { return; }
                // Eine einzelne abgebrochene Leitung beginnt neu.
                catch (Exception error) when (error is HttpRequestException or IOException) { problem = error; Interlocked.Increment(ref breaks); await Task.Delay(200, CancellationToken.None).ConfigureAwait(false); }
            }
        }
        var workers = Task.WhenAll(Enumerable.Range(0, Lines).Select(line => Task.Run(() => Work(line), CancellationToken.None)));
        try
        {
            while (clock.Elapsed < Length && Volatile.Read(ref refused) is null && Volatile.Read(ref breaks) <= Lines) await Task.Delay(50, cancel).ConfigureAwait(false);
            double start = Warmup.TotalSeconds, end = clock.Elapsed.TotalSeconds;
            Volatile.Write(ref isOver, true);
            if (tail > TimeSpan.Zero) await Task.WhenAny(workers, Task.Delay(tail, cancel)).ConfigureAwait(false);
            cancel.ThrowIfCancellationRequested();
            var all = pieces.ToArray(); var moved = all.Sum(piece => piece.Within(start, end));
            // Lehnt der Server mittendrin ab, zählt nur, was bis dahin sicher gemessen ist.
            if (refused is not null && end - start < 1) throw refused;
            // Reißen ständig Leitungen ab, landet ein Teil der Daten nie beim Server und der Wert wäre falsch.
            if (breaks > Lines || moved <= 0 || refused is null && end - all.Max(piece => piece.To) > Silence.TotalSeconds) throw trouble(problem);
            return moved * 8 / (end - start);
        }
        finally { stop.Cancel(); await workers.ConfigureAwait(false); }
    }

    private static async Task Fetch(HttpClient client, string path, Stopwatch clock, Action<Piece> count, CancellationToken stop)
    {
        using var answer = await client.GetAsync(path, HttpCompletionOption.ResponseHeadersRead, stop).ConfigureAwait(false);
        Refused.Check(answer);
        using var stream = await answer.Content.ReadAsStreamAsync(stop).ConfigureAwait(false);
        var buffer = new byte[1 << 16]; var last = clock.Elapsed.TotalSeconds;
        while (await stream.ReadAsync(buffer, stop).ConfigureAwait(false) is > 0 and var read) { var now = clock.Elapsed.TotalSeconds; count(new(read, last, now)); last = now; }
    }

    /// <summary>
    /// Zählt erst, wenn der Server alles bestätigt hat. Vorher kann es noch in einem Zwischenspeicher dieses PCs liegen.
    /// Liefert die nächste Größe: groß genug, dass die Leitung voll bleibt, klein genug, dass oft genug gezählt wird.
    /// </summary>
    private static async Task<int> Send(HttpClient client, string path, int size, double trip, Stopwatch clock, Action<Piece> count, CancellationToken stop)
    {
        var from = clock.Elapsed.TotalSeconds;
        using var request = new HttpRequestMessage(HttpMethod.Post, path) { Content = new Noise(size) };
        using var answer = await client.SendAsync(request, stop).ConfigureAwait(false);
        Refused.Check(answer);
        var to = clock.Elapsed.TotalSeconds; count(new(size, from, to));
        // Der Hin- und Rückweg der Bestätigung gehört nicht zur Übertragung.
        var time = to - from - trip;
        return time < .06 + trip ? Math.Min(size * 4, Portion) : time < .25 + 2 * trip ? Math.Min(size * 2, Portion) : time > .7 + 4 * trip ? Math.Max(size / 2, 1 << 13) : size;
    }

    /// <summary>Zufallsdaten, damit unterwegs niemand sie zusammenpacken kann. Sie enthalten nichts von diesem PC.</summary>
    private sealed class Noise : HttpContent
    {
        private static readonly byte[] data = MakeData();
        private static byte[] MakeData() { var bytes = new byte[1 << 16]; Random.Shared.NextBytes(bytes); return bytes; }
        private readonly int size;
        public Noise(int size) { this.size = size; Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream"); }
        protected override bool TryComputeLength(out long length) { length = size; return true; }
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => SerializeToStreamAsync(stream, context, default);
        protected override async Task SerializeToStreamAsync(Stream stream, TransportContext? context, CancellationToken stop)
        {
            for (var left = size; left > 0; left -= data.Length) await stream.WriteAsync(data.AsMemory(0, Math.Min(left, data.Length)), stop).ConfigureAwait(false);
        }
    }
}
