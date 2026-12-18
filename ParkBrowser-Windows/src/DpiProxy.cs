using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Text;

namespace ParkBrowserWin;

// Local HTTP CONNECT proxy with TLS ClientHello desync strategies for bypassing DPI.
// No decryption: bytes are relayed untouched, only the first client flight is reshaped.
//
// Honest scope (what a user-mode proxy can do, no driver / raw sockets):
//  - segmentation and re-fragmentation of the ClientHello (split at chosen markers,
//    multiple splits, TLS record re-chunking). These defeat DPI that only inspects
//    one segment or one record.
//  - NO out-of-order delivery: the kernel assigns TCP sequence numbers in send order,
//    so sending half B before half A makes the server reassemble corrupt data. Zapret's
//    "disorder" works because it injects forged packets with real sequence numbers via
//    WinDivert - impossible from a browser process. Anything claiming otherwise here
//    would silently break the site.
public sealed class DpiProxy : IDisposable
{
    // Ordered cheapest-first; ProbeAsync keeps the first one that completes a real handshake.
    public static readonly string[] StrategyNames = {
        "split", "split-host", "multisplit", "record-split", "record-triple", "byte-split"
    };

    // Sites that answer normally inside Russia, so reshaping their traffic buys nothing
    // and only risks breaking a working site. Matched by domain suffix.
    public static readonly string[] BuiltInExcluded = {
        "yandex.ru", "ya.ru", "yandex.com", "yastatic.net",
        "vk.com", "vk.ru", "vkvideo.ru", "userapi.com",
        "ok.ru", "mail.ru", "max.ru",
        "ozon.ru", "wildberries.ru", "wb.ru", "avito.ru",
        "sberbank.ru", "sber.ru", "alfabank.ru", "tinkoff.ru", "tbank.ru", "vtb.ru", "gazprombank.ru",
        "gosuslugi.ru", "mos.ru", "nalog.gov.ru", "nalog.ru",
        "rutube.ru", "dzen.ru", "kinopoisk.ru", "ivi.ru", "2gis.ru",
        "habr.com", "github.com"
    };

    private readonly TcpListener _listener;
    private readonly CancellationTokenSource _cts = new();
    // host -> strategy; null value means tried and nothing worked.
    private readonly Dictionary<string, string?> _hostStrategy = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _lock = new();

    public int Port { get; }
    // Hosts the user excluded from packet analysis (bypassed) - persisted in settings.
    public HashSet<string> BypassHosts { get; } = new(StringComparer.OrdinalIgnoreCase);
    public event Action<string>? Log;

    public bool Started { get; private set; }

    public DpiProxy(int port)
    {
        Port = port;
        _listener = new TcpListener(IPAddress.Loopback, port);
    }

    public void Start()
    {
        try { _listener.Start(); Started = true; } catch { Started = false; return; }
        _ = Task.Run(AcceptLoopAsync);
    }

    private async Task AcceptLoopAsync()
    {
        while (!_cts.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(_cts.Token); } catch { break; }
            _ = Task.Run(() => HandleClientAsync(client));
        }
    }

    private async Task HandleClientAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                client.NoDelay = true;
                var stream = client.GetStream();
                var head = await ReadHeadAsync(stream);
                if (head == null) return;
                var lines = head.Split(new[] { "\r\n" }, StringSplitOptions.None);
                if (lines.Length == 0) return;
                var first = lines[0].Split(' ');
                if (first.Length < 2) return;
                string method = first[0].ToUpperInvariant();
                string target = first[1];
                if (method != "CONNECT")
                {
                    // Plain http:// through the proxy: forward as-is.
                    await ForwardPlainAsync(stream, head);
                    return;
                }
                string host; int port;
                ParseAuthority(target, out host, out port);
                if (string.IsNullOrWhiteSpace(host)) return;
                using var upstream = new TcpClient();
                await upstream.ConnectAsync(host, port);
                upstream.NoDelay = true;
                var up = upstream.GetStream();
                var okResp = Encoding.ASCII.GetBytes("HTTP/1.1 200 Connection Established\r\n\r\n");
                await stream.WriteAsync(okResp);

                string? strategy = null;
                bool bypass;
                // Whitelisted Russian sites keep their traffic untouched even if a
                // bypass entry was saved for them earlier.
                bypass = MatchesBypass(host) && !IsExcluded(host);
                strategy = StrategyFor(host);

                // First client flight carries the TLS ClientHello when it is HTTPS.
                var firstBuf = new byte[16384];
                int n = await stream.ReadAsync(firstBuf);
                if (n <= 0) return;
                var firstData = firstBuf.AsSpan(0, n).ToArray();
                if (!bypass || strategy == null || !IsTlsHandshake(firstData))
                {
                    await up.WriteAsync(firstData);
                }
                else
                {
                    await SendDesyncedAsync(up, firstData, strategy);
                }
                var c2u = PumpAsync(stream, up);
                var u2c = PumpAsync(up, stream);
                await Task.WhenAny(c2u, u2c);
            }
            catch { }
        }
    }

    private async Task ForwardPlainAsync(NetworkStream stream, string head)
    {
        try
        {
            var lines = head.Split(new[] { "\r\n" }, StringSplitOptions.None);
            var parts = lines[0].Split(' ');
            if (parts.Length < 3) return;
            var uri = new Uri(parts[1]);
            using var upstream = new TcpClient();
            await upstream.ConnectAsync(uri.Host, uri.Port);
            var up = upstream.GetStream();
            var sb = new StringBuilder();
            sb.Append(parts[0]).Append(' ').Append(uri.PathAndQuery).Append(" HTTP/1.1\r\n");
            for (int i = 1; i < lines.Length; i++)
            {
                if (lines[i].Length == 0) continue;
                if (lines[i].StartsWith("Proxy-", StringComparison.OrdinalIgnoreCase)) continue;
                sb.Append(lines[i]).Append("\r\n");
            }
            sb.Append("\r\n");
            var hb = Encoding.ASCII.GetBytes(sb.ToString());
            await up.WriteAsync(hb);
            await Task.WhenAny(PumpAsync(stream, up), PumpAsync(up, stream));
        }
        catch { }
    }

    // Build a minimal TLS 1.2/1.3 ClientHello with SNI for the given host.
    // Try each strategy against this host and keep the first that completes a REAL
    // TLS handshake (certificate received). A bare server byte is not enough: DPI or the
    // server itself can answer a corrupt flight with an alert, which used to be counted
    // as success while the site stayed broken.
    public async Task<string?> ProbeAsync(string host, int port, CancellationToken ct)
    {
        foreach (var strat in StrategyNames)
        {
            if (ct.IsCancellationRequested) return null;
            try
            {
                using var tcp = new TcpClient();
                var conn = tcp.ConnectAsync(host, port);
                if (await Task.WhenAny(conn, Task.Delay(5000, ct)) != conn) continue;
                await conn;
                tcp.NoDelay = true;
                // Wrap the socket so SslStream's own ClientHello is what gets reshaped:
                // the handshake then proves the strategy works with a genuine hello.
                using var ds = new DesyncStream(tcp.GetStream(), strat);
                using var ssl = new SslStream(ds, false, (_, _, _, _) => true);
                var auth = ssl.AuthenticateAsClientAsync(new SslClientAuthenticationOptions { TargetHost = host }, ct);
                if (await Task.WhenAny(auth, Task.Delay(6000, ct)) == auth && !auth.IsFaulted)
                {
                    Log?.Invoke($"{strat}: рукопожатие с {host} завершено");
                    return strat;
                }
            }
            catch { }
        }
        return null;
    }

    private static async Task PumpAsync(NetworkStream from, NetworkStream to)
    {
        var buf = new byte[65536];
        try
        {
            int n;
            while ((n = await from.ReadAsync(buf)) > 0)
            {
                await to.WriteAsync(buf.AsMemory(0, n));
            }
        }
        catch { }
        finally { try { to.Close(); } catch { } }
    }

    private async Task SendDesyncedAsync(NetworkStream up, byte[] data, string strategy)
    {
        int sniStart = FindSni(data, out int sniEnd);
        int mid = sniStart >= 0 ? sniStart + Math.Max(1, (sniEnd - sniStart) / 2) : Math.Min(data.Length - 1, 5);
        switch (strategy)
        {
            case "split":
                await WriteChunksAsync(up, data, new[] { mid });
                break;
            case "split-host":
                // Cut exactly where the host name starts: DPI keying on SNI never sees it whole.
                await WriteChunksAsync(up, data, new[] { sniStart > 0 ? sniStart : mid });
                break;
            case "multisplit":
                // Zapret's multisplit: several cuts across the hello, all in order.
                await WriteChunksAsync(up, data, sniStart > 0
                    ? new[] { 1, sniStart, sniEnd > 0 ? sniEnd : mid }
                    : new[] { 1, mid });
                break;
            case "byte-split":
                for (int i = 0; i < Math.Min(data.Length, mid + 3); i++)
                {
                    await up.WriteAsync(data.AsMemory(i, 1));
                    await Task.Delay(4);
                }
                if (mid + 3 < data.Length) await up.WriteAsync(data.AsMemory(mid + 3));
                break;
            case "record-split":
                // Re-fragment the ClientHello into two TLS records: DPI that only parses
                // the first record sees a truncated hello without the full SNI.
                await WriteRecordsAsync(up, data, new[] { mid });
                break;
            case "record-triple":
                await WriteRecordsAsync(up, data, sniStart > 0 ? new[] { 1, sniStart } : new[] { 1, mid });
                break;
            default:
                await up.WriteAsync(data);
                break;
        }
    }

    // Write the buffer as consecutive chunks cut at `cuts` (sorted, clamped), pausing
    // between them so the peer receives them as separate TCP segments.
    private static async Task WriteChunksAsync(NetworkStream up, byte[] data, int[] cuts)
    {
        int prev = 0;
        foreach (var raw in cuts.Select(c => Math.Clamp(c, 1, data.Length - 1)).Distinct().OrderBy(c => c))
        {
            if (raw <= prev) continue;
            await up.WriteAsync(data.AsMemory(prev, raw - prev));
            await Task.Delay(20);
            prev = raw;
        }
        if (prev < data.Length) await up.WriteAsync(data.AsMemory(prev));
    }

    // Re-chunk the first handshake record at `cuts`, writing each piece as its own
    // TLS record with a pause. Record framing is legal to re-chunk: the server
    // reassembles handshake bytes across records.
    private static async Task WriteRecordsAsync(NetworkStream up, byte[] d, int[] cuts)
    {
        var pieces = RefragmentRecords(d, cuts);
        if (pieces == null || pieces.Count == 0) { await up.WriteAsync(d); return; }
        foreach (var rec in pieces)
        {
            await up.WriteAsync(rec);
            await Task.Delay(20);
        }
    }

    // Split the first TLS record carrying the ClientHello into one record per chunk.
    private static List<byte[]>? RefragmentRecords(byte[] d, int[] cuts)
    {
        try
        {
            if (d.Length < 6 || d[0] != 0x16) return null;
            int recLen = (d[3] << 8) | d[4];
            int end = Math.Min(d.Length, 5 + recLen);
            if (end <= 5) return null;
            var hs = d.AsSpan(5, end - 5).ToArray();
            var bounds = new List<int> { 0 };
            foreach (var raw in cuts.Select(c => Math.Clamp(c - 5, 1, hs.Length - 1)).Distinct().OrderBy(c => c))
                if (raw > bounds[^1]) bounds.Add(raw);
            bounds.Add(hs.Length);
            var outp = new List<byte[]>();
            for (int i = 0; i < bounds.Count - 1; i++)
            {
                int len = bounds[i + 1] - bounds[i];
                var rec = new byte[5 + len];
                rec[0] = 0x16; rec[1] = 0x03; rec[2] = 0x01;
                rec[3] = (byte)(len >> 8); rec[4] = (byte)len;
                Array.Copy(hs, bounds[i], rec, 5, len);
                outp.Add(rec);
            }
            if (end < d.Length) outp.Add(d.Skip(end).ToArray());
            return outp;
        }
        catch { return null; }
    }

    private static bool IsTlsHandshake(byte[] b) => b.Length > 5 && b[0] == 0x16 && b[1] == 0x03;

    public static int FindSniStatic(byte[] d, out int sniEnd) => FindSni(d, out sniEnd);

    // Locate the SNI host name inside a TLS ClientHello (extensions block, server_name).
    private static int FindSni(byte[] d, out int sniEnd)
    {
        sniEnd = -1;
        try
        {
            if (!IsTlsHandshake(d)) return -1;
            int p = 5 + 4; // record header + handshake header
            p += 2 + 32;   // version + random
            if (p >= d.Length) return -1;
            p += 1 + d[p]; // session id
            if (p + 2 > d.Length) return -1;
            int cs = (d[p] << 8) | d[p + 1]; p += 2 + cs;
            if (p >= d.Length) return -1;
            p += 1 + d[p]; // compression methods
            if (p + 2 > d.Length) return -1;
            int extLen = (d[p] << 8) | d[p + 1]; p += 2;
            int extEnd = Math.Min(d.Length, p + extLen);
            while (p + 4 <= extEnd)
            {
                int type = (d[p] << 8) | d[p + 1];
                int len = (d[p + 2] << 8) | d[p + 3];
                p += 4;
                if (type == 0)
                {
                    // server_name list: 2 bytes list len, then 1 type + 2 len + name
                    if (p + 5 <= d.Length)
                    {
                        int np = p + 2;
                        int nl = (d[np + 1] << 8) | d[np + 2];
                        int ns = np + 3;
                        sniEnd = Math.Min(d.Length, ns + nl);
                        return ns;
                    }
                }
                p += len;
            }
        }
        catch { }
        return -1;
    }

    private static void ParseAuthority(string authority, out string host, out int port)
    {
        host = authority; port = 443;
        int c = authority.LastIndexOf(':');
        if (c > 0) { host = authority.Substring(0, c); int.TryParse(authority.Substring(c + 1), out port); if (port <= 0) port = 443; }
        host = host.Trim('[', ']');
    }

    // True for the built-in whitelist of sites reachable in Russia without a bypass.
    public static bool IsExcluded(string host)
    {
        host = (host ?? "").Trim().ToLowerInvariant().TrimEnd('.');
        if (host.Length == 0) return false;
        foreach (var h in BuiltInExcluded)
            if (host == h || host.EndsWith("." + h)) return true;
        return false;
    }

    public bool MatchesBypass(string host)
    {
        host = (host ?? "").Trim().ToLowerInvariant();
        foreach (var h in BypassHosts)
        {
            if (h.Length == 0) continue;
            if (host == h || host.EndsWith("." + h)) return true;
        }
        return false;
    }

    public string? StrategyFor(string host)
    {
        // Suffix match, like the bypass list: a strategy pinned for youtube.com
        // must also serve www.youtube.com and m.youtube.com.
        host = (host ?? "").Trim().ToLowerInvariant();
        lock (_lock)
        {
            string? best = null; int bestLen = -1;
            foreach (var kv in _hostStrategy)
            {
                if (kv.Value == null) continue;
                if (host != kv.Key && !host.EndsWith("." + kv.Key)) continue;
                if (kv.Key.Length > bestLen) { best = kv.Value; bestLen = kv.Key.Length; }
            }
            return best;
        }
    }

    public void SetStrategy(string host, string? strategy)
    {
        lock (_lock) { _hostStrategy[host.ToLowerInvariant()] = strategy; }
    }

    // Try every strategy against this host over plain TCP+TLS-ish probe:
    // connect, send the real ClientHello, wait for any server bytes.

    private static async Task<string?> ReadHeadAsync(NetworkStream s)
    {
        var sb = new StringBuilder();
        var one = new byte[1];
        try
        {
            while (sb.Length < 65536)
            {
                int n = await s.ReadAsync(one);
                if (n <= 0) return null;
                sb.Append((char)one[0]);
                if (sb.Length >= 4 && sb[sb.Length - 4] == '\r' && sb[sb.Length - 3] == '\n' && sb[sb.Length - 2] == '\r' && sb[sb.Length - 1] == '\n') break;
            }
        }
        catch { return null; }
        return sb.ToString();
    }

    public void Dispose()
    {
        try { _cts.Cancel(); } catch { }
        try { _listener.Stop(); } catch { }
        _cts.Dispose();
    }
}

// Stream wrapper used by the probe: every write passes through untouched except the
// first TLS handshake record, which is segmented according to the strategy. Reads go
// straight to the socket. Lets SslStream produce a genuine ClientHello while we control
// how it hits the wire.
internal sealed class DesyncStream : Stream
{
    private readonly NetworkStream _inner;
    private readonly string _strategy;
    private bool _first = true;

    public DesyncStream(NetworkStream inner, string strategy) { _inner = inner; _strategy = strategy; }

    public override async ValueTask WriteAsync(ReadOnlyMemory<byte> buffer, CancellationToken ct = default)
    {
        if (_first && buffer.Length > 5 && buffer.Span[0] == 0x16)
        {
            _first = false;
            var data = buffer.ToArray();
            int sniStart = DpiProxy.FindSniStatic(data, out int sniEnd);
            int mid = sniStart >= 0 ? sniStart + Math.Max(1, (sniEnd - sniStart) / 2) : Math.Min(data.Length - 1, 5);
            var cuts = _strategy switch
            {
                "split" => new[] { mid },
                "split-host" => new[] { sniStart > 0 ? sniStart : mid },
                "multisplit" => sniStart > 0 ? new[] { 1, sniStart, sniEnd } : new[] { 1, mid },
                "record-split" or "record-triple" => new[] { _strategy == "record-triple" && sniStart > 0 ? sniStart : mid },
                _ => new[] { mid }
            };
            int prev = 0;
            foreach (var raw in cuts.Select(c => Math.Clamp(c, 1, data.Length - 1)).Distinct().OrderBy(c => c))
            {
                if (raw <= prev) continue;
                await _inner.WriteAsync(data.AsMemory(prev, raw - prev), ct);
                await Task.Delay(15, ct);
                prev = raw;
            }
            if (prev < data.Length) await _inner.WriteAsync(data.AsMemory(prev), ct);
            return;
        }
        _first = false;
        await _inner.WriteAsync(buffer, ct);
    }

    public override void Write(byte[] buffer, int offset, int count)
        => WriteAsync(new ReadOnlyMemory<byte>(buffer, offset, count)).AsTask().GetAwaiter().GetResult();

    public override Task WriteAsync(byte[] buffer, int offset, int count, CancellationToken ct)
        => WriteAsync(new ReadOnlyMemory<byte>(buffer, offset, count), ct).AsTask();

    public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
    public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken ct) => _inner.ReadAsync(buffer, offset, count, ct);
    public override ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken ct = default) => _inner.ReadAsync(buffer, ct);
    public override bool CanRead => true;
    public override bool CanWrite => true;
    public override bool CanSeek => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() => _inner.Flush();
    public override Task FlushAsync(CancellationToken ct) => _inner.FlushAsync(ct);
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
}
