using System.Net;
using System.Net.Sockets;
using System.Text;

namespace ParkBrowserWin;

// Local HTTP CONNECT proxy with TLS ClientHello desync strategies for bypassing DPI.
// No decryption: bytes are relayed untouched, only the first client flight is reshaped.
public sealed class DpiProxy : IDisposable
{
    public static readonly string[] StrategyNames = { "split", "disorder", "splice", "byte-split", "split-host", "disorder-host", "oob", "record-split" };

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
                bypass = MatchesBypass(host);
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
    // Enough for a real server to answer (ServerHello) so a probe can tell
    // whether the desynced flight got through the DPI untouched.
    public static byte[] MinimalClientHello(string host)
    {
        var sni = Encoding.ASCII.GetBytes(host ?? "");
        var body = new List<byte>();
        void U16(int v) { body.Add((byte)(v >> 8)); body.Add((byte)v); }
        void Vec16(byte[] b) { U16(b.Length); body.AddRange(b); }
        // legacy_version TLS 1.2
        body.AddRange(new byte[] { 0x03, 0x03 });
        // random
        var rnd = new byte[32]; Random.Shared.NextBytes(rnd); body.AddRange(rnd);
        // session id
        body.Add(32); var sid = new byte[32]; Random.Shared.NextBytes(sid); body.AddRange(sid);
        // cipher suites: TLS_AES_128_GCM_SHA256, TLS_AES_256_GCM_SHA384, ECDHE_RSA_AES128_GCM_SHA256, ECDHE_ECDSA_AES128_GCM_SHA256
        Vec16(new byte[] { 0x13, 0x01, 0x13, 0x02, 0xC0, 0x2F, 0xC0, 0x2B });
        // compression
        body.Add(1); body.Add(0);
        // extensions
        var ext = new List<byte>();
        void Ext(int type, byte[] data) { ext.Add((byte)(type >> 8)); ext.Add((byte)type); ext.Add((byte)(data.Length >> 8)); ext.Add((byte)data.Length); ext.AddRange(data); }
        // server_name
        var snData = new List<byte>();
        snData.Add((byte)(sni.Length + 3 >> 8)); snData.Add((byte)(sni.Length + 3));
        snData.Add(0); snData.Add((byte)(sni.Length >> 8)); snData.Add((byte)sni.Length); snData.AddRange(sni);
        Ext(0, snData.ToArray());
        // supported_groups x25519, secp256r1
        Ext(10, new byte[] { 0, 4, 0, 29, 0, 23 });
        // ec_point_formats
        Ext(11, new byte[] { 1, 0 });
        // signature_algorithms
        Ext(13, new byte[] { 0, 6, 4, 3, 8, 4, 4, 1 });
        // supported_versions TLS1.3 + TLS1.2
        Ext(43, new byte[] { 4, 3, 4, 3, 3 });
        // key_share: x25519 group with dummy 32-byte share
        var ks = new List<byte> { 0, 36, 0, 29, 0, 32 }; var share = new byte[32]; Random.Shared.NextBytes(share); ks.AddRange(share);
        Ext(51, ks.ToArray());
        // alpn http/1.1
        Ext(16, new byte[] { 0, 12, 8, (byte)'h', (byte)'t', (byte)'t', (byte)'p', (byte)'/', (byte)'1', (byte)'.', (byte)'1' });
        U16(ext.Count); body.AddRange(ext);
        var hs = new List<byte> { 0x01 };
        int blen = body.Count; hs.Add((byte)(blen >> 16)); hs.Add((byte)(blen >> 8)); hs.Add((byte)blen); hs.AddRange(body);
        var rec = new List<byte> { 0x16, 0x03, 0x01 };
        int hlen = hs.Count; rec.Add((byte)(hlen >> 8)); rec.Add((byte)hlen); rec.AddRange(hs);
        return rec.ToArray();
    }

    // Try each strategy against this host: connect, send the ClientHello desynced,
    // wait for any server bytes (ServerHello means the handshake reached it).
    public async Task<string?> ProbeAsync(string host, int port, byte[] clientHello, CancellationToken ct)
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
                var s = tcp.GetStream();
                await SendDesyncedAsync(s, clientHello, strat);
                var buf = new byte[1024];
                var readTask = s.ReadAsync(buf, ct).AsTask();
                if (await Task.WhenAny(readTask, Task.Delay(4000, ct)) == readTask)
                {
                    int rn = await readTask;
                    if (rn > 0)
                    {
                        Log?.Invoke($"{strat}: ответ от {host}");
                        return strat;
                    }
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
        int cut = sniStart >= 0 ? Math.Min(sniEnd, sniStart + Math.Max(1, (sniEnd - sniStart) / 2)) : Math.Min(data.Length - 1, 5);
        switch (strategy)
        {
            case "split":
                await up.WriteAsync(data.AsMemory(0, cut));
                await Task.Delay(25);
                await up.WriteAsync(data.AsMemory(cut));
                break;
            case "disorder":
                await up.WriteAsync(data.AsMemory(cut));
                await Task.Delay(15);
                await up.WriteAsync(data.AsMemory(0, cut));
                break;
            case "splice":
                await up.WriteAsync(data.AsMemory(0, Math.Max(1, cut - 1)));
                await Task.Delay(20);
                await up.WriteAsync(data.AsMemory(Math.Max(1, cut - 1), 1));
                await Task.Delay(20);
                await up.WriteAsync(data.AsMemory(Math.Max(1, cut)));
                break;
            case "byte-split":
                for (int i = 0; i < Math.Min(data.Length, cut + 3); i++)
                {
                    await up.WriteAsync(data.AsMemory(i, 1));
                    await Task.Delay(4);
                }
                if (cut + 3 < data.Length) await up.WriteAsync(data.AsMemory(cut + 3));
                break;
            case "split-host":
                // Cut exactly where the host name starts: DPI that keys on SNI never sees it whole.
                if (sniStart > 0)
                {
                    await up.WriteAsync(data.AsMemory(0, sniStart));
                    await Task.Delay(25);
                    await up.WriteAsync(data.AsMemory(sniStart));
                }
                else await up.WriteAsync(data);
                break;
            case "disorder-host":
                if (sniStart > 0)
                {
                    await up.WriteAsync(data.AsMemory(sniStart));
                    await Task.Delay(15);
                    await up.WriteAsync(data.AsMemory(0, sniStart));
                }
                else await up.WriteAsync(data);
                break;
            case "oob":
                // Urgent-data trick: a dummy OOB byte between the halves makes some DPIs
                // lose track of the stream while the peer discards the urgent byte.
                await up.WriteAsync(data.AsMemory(0, cut));
                try { up.Socket.Send(new byte[] { 0 }, 0, 1, SocketFlags.OutOfBand); } catch { }
                await Task.Delay(15);
                await up.WriteAsync(data.AsMemory(cut));
                break;
            case "record-split":
                // Re-fragment the ClientHello into two TLS records: DPI that only parses
                // the first record sees a truncated hello without the full SNI.
                var refrag = RefragmentRecords(data, cut);
                if (refrag == null) { await up.WriteAsync(data); break; }
                int firstRec = 5 + ((refrag[3] << 8) | refrag[4]);
                await up.WriteAsync(refrag.AsMemory(0, Math.Min(firstRec, refrag.Length)));
                await Task.Delay(20);
                if (firstRec < refrag.Length) await up.WriteAsync(refrag.AsMemory(firstRec));
                break;
            default:
                await up.WriteAsync(data);
                break;
        }
    }

    // Split the first TLS record carrying the ClientHello into two records at `cut`.
    // Record framing is legal to re-chunk: the server reassembles handshake bytes.
    private static byte[]? RefragmentRecords(byte[] d, int cut)
    {
        try
        {
            if (d.Length < 6 || d[0] != 0x16) return null;
            int recLen = (d[3] << 8) | d[4];
            int end = Math.Min(d.Length, 5 + recLen);
            if (end <= 5) return null;
            var hs = d.AsSpan(5, end - 5).ToArray();
            int c = Math.Clamp(cut - 5, 1, hs.Length - 1);
            var outp = new List<byte>(d.Length + 5);
            void Rec(ReadOnlySpan<byte> payload)
            {
                outp.Add(0x16); outp.Add(0x03); outp.Add(0x01);
                outp.Add((byte)(payload.Length >> 8)); outp.Add((byte)payload.Length);
                outp.AddRange(payload.ToArray());
            }
            Rec(hs.AsSpan(0, c));
            Rec(hs.AsSpan(c));
            if (end < d.Length) outp.AddRange(d.Skip(end));
            return outp.ToArray();
        }
        catch { return null; }
    }

    private static bool IsTlsHandshake(byte[] b) => b.Length > 5 && b[0] == 0x16 && b[1] == 0x03;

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
        lock (_lock) { return _hostStrategy.TryGetValue(host.ToLowerInvariant(), out var s) ? s : null; }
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
