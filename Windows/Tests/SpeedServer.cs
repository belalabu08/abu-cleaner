using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Text;

/// <summary>Kleiner Testserver auf diesem Rechner. Er überträgt genau so schnell, wie man ihm sagt.</summary>
sealed class SpeedServer : IDisposable
{
    public enum Mood { Good, Refuses, RefusesUpload, Silent, Redirects, StopsMidway, Closes }
    private readonly TcpListener listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource stop = new();
    private readonly Mood mood; private readonly Pace down, up;
    public Uri Address { get; }

    public SpeedServer(double down, double up, Mood mood = Mood.Good)
    {
        this.mood = mood; this.down = new(down / 8); this.up = new(up / 8);
        listener.Start(); Address = new($"http://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}");
        _ = Task.Run(async () => { try { while (true) { var client = await listener.AcceptTcpClientAsync(stop.Token); _ = Task.Run(() => Serve(client)); } } catch (Exception) { } });
    }
    public void Dispose() { stop.Cancel(); listener.Stop(); }

    /// <summary>Alle Leitungen teilen sich dieselbe Geschwindigkeit.</summary>
    private sealed class Pace(double perSecond)
    {
        private readonly Stopwatch clock = Stopwatch.StartNew(); private double free;
        public async Task Take(int bytes, CancellationToken stop)
        {
            double wait; lock (clock) { var now = clock.Elapsed.TotalSeconds; free = Math.Max(free, now) + bytes / perSecond; wait = free - now; }
            if (wait > .002) await Task.Delay(TimeSpan.FromSeconds(wait), stop);
        }
    }

    private async Task Serve(TcpClient client)
    {
        using var _ = client; client.NoDelay = true; client.ReceiveBufferSize = client.SendBufferSize = 1 << 14;
        var piece = new byte[4096]; var stream = client.GetStream();
        try
        {
            if (mood == Mood.Closes) if (await stream.ReadAsync(piece, stop.Token) >= 0) return;
            while (!stop.IsCancellationRequested)
            {
                var head = new StringBuilder(); var one = new byte[1];
                while (!head.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal)) { if (await stream.ReadAsync(one, stop.Token) == 0) return; head.Append((char)one[0]); }
                var request = head.ToString(); var isUpload = request.StartsWith("POST", StringComparison.Ordinal);
                Task Say(string status, long length, string extra = "") => stream.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Length: {length}\r\n{extra}\r\n"), stop.Token).AsTask();
                if (mood == Mood.Silent) { await Task.Delay(-1, stop.Token); return; }
                if (mood == Mood.Refuses || mood == Mood.RefusesUpload && isUpload) { await Say("429 Too Many Requests", 0, "Connection: close\r\n"); return; }
                if (mood == Mood.Redirects) { await Say("302 Found", 0, "Location: http://127.0.0.1/anmelden\r\n"); continue; }
                if (isUpload)
                {
                    var left = long.Parse(request.Split("Content-Length: ")[1].Split("\r\n")[0]);
                    while (left > 0) { var read = await stream.ReadAsync(piece, stop.Token); if (read == 0) return; left -= read; await up.Take(read, stop.Token); }
                    await Say("200 OK", 0); continue;
                }
                var size = request.Contains("/large ", StringComparison.Ordinal) ? 8_000_000_000 : 1; await Say("200 OK", size);
                for (long sent = 0; sent < size; sent += piece.Length)
                {
                    if (mood == Mood.StopsMidway && sent > 400_000) { await Task.Delay(-1, stop.Token); return; }
                    var part = (int)Math.Min(piece.Length, size - sent); await down.Take(part, stop.Token); await stream.WriteAsync(piece.AsMemory(0, part), stop.Token);
                }
            }
        }
        catch (Exception) { }
    }
}
