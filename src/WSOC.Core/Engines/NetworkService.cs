using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;
using Wsoc.Core.Models;
using Wsoc.Core.Safety;

namespace Wsoc.Core.Engines;

public sealed class NetworkService
{
    private readonly WsocLogger _logger;

    public NetworkService(WsocLogger logger)
    {
        _logger = logger;
    }

    public async Task<NetworkOverview> GetOverviewAsync(CancellationToken ct = default)
    {
        var adapters = new List<NetworkAdapterInfo>();
        string primaryType = "Unknown";

        foreach (var nic in NetworkInterface.GetAllNetworkInterfaces()
                     .Where(n => n.NetworkInterfaceType is not NetworkInterfaceType.Loopback and not NetworkInterfaceType.Tunnel)
                     .Where(n => !n.Name.Contains("WFP", StringComparison.OrdinalIgnoreCase) &&
                                 !n.Name.Contains("QoS", StringComparison.OrdinalIgnoreCase) &&
                                 !n.Name.Contains("Filter", StringComparison.OrdinalIgnoreCase) &&
                                 !n.Name.Contains("Virtual WiFi", StringComparison.OrdinalIgnoreCase))
                     .OrderByDescending(n => n.OperationalStatus == OperationalStatus.Up)
                     .ThenByDescending(n => n.Speed))
        {
            try
            {
                var props = nic.GetIPProperties();
                var ipv4 = props.UnicastAddresses
                    .FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork)?.Address.ToString() ?? "";
                var ipv6 = props.UnicastAddresses
                    .FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetworkV6 && !a.Address.IsIPv6LinkLocal)?.Address.ToString() ?? "";
                var gw = props.GatewayAddresses
                    .FirstOrDefault(g => g.Address.AddressFamily == AddressFamily.InterNetwork)?.Address.ToString() ?? "";
                var dns = string.Join(", ", props.DnsAddresses.Where(d => d.AddressFamily == AddressFamily.InterNetwork).Select(d => d.ToString()));
                var mtu = 0;
                try { mtu = props.GetIPv4Properties()?.Mtu ?? 0; } catch { }
                var dhcp = false;
                try { dhcp = props.GetIPv4Properties()?.IsDhcpEnabled ?? false; } catch { }
                var isWifi = nic.NetworkInterfaceType == NetworkInterfaceType.Wireless80211;
                var mac = string.Join(":", nic.GetPhysicalAddress().GetAddressBytes().Select(b => b.ToString("X2")));

                if (primaryType == "Unknown" && nic.OperationalStatus == OperationalStatus.Up && !string.IsNullOrEmpty(gw))
                    primaryType = isWifi ? "Wi-Fi" : "Ethernet";

                adapters.Add(new NetworkAdapterInfo(
                    nic.Name, nic.Description, nic.NetworkInterfaceType.ToString(),
                    nic.OperationalStatus.ToString(),
                    Math.Round(nic.Speed / 1_000_000.0, 0),
                    mac, ipv4, ipv6, gw, dns, dhcp, mtu, isWifi));
            }
            catch { }
        }

        var tcpRes = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("netsh.exe"),
            ["int", "tcp", "show", "global"], 10_000, ct: ct).ConfigureAwait(false);
        var autoTune = ExtractNetshSetting(tcpRes.StdOut, @"Receive Window Auto-Tuning Level\s*:\s*(.+)");
        var rss = ExtractNetshSetting(tcpRes.StdOut, @"Receive-Side Scaling State\s*:\s*(.+)");

        var healthy = autoTune.Contains("normal", StringComparison.OrdinalIgnoreCase) &&
                      rss.Contains("enabled", StringComparison.OrdinalIgnoreCase);

        return new NetworkOverview(adapters, autoTune, rss, primaryType, healthy, DateTime.Now);
    }

    public async Task<IReadOnlyList<LatencyBenchmarkItem>> RunLatencyBenchmarkAsync(CancellationToken ct = default)
    {
        var targets = new List<(string Label, string Host)>();
        var gw = FindDefaultGateway();
        if (!string.IsNullOrWhiteSpace(gw))
            targets.Add(("Default Gateway", gw));
        targets.Add(("Cloudflare DNS", "1.1.1.1"));
        targets.Add(("Google DNS", "8.8.8.8"));
        targets.Add(("Quad9 DNS", "9.9.9.9"));

        var results = new List<LatencyBenchmarkItem>();
        foreach (var (label, host) in targets)
        {
            ct.ThrowIfCancellationRequested();
            var item = await PingTargetAsync(label, host, count: 4, ct).ConfigureAwait(false);
            results.Add(item);
        }
        return results;
    }

    public async Task<IReadOnlyList<DnsBenchmarkItem>> RunDnsBenchmarkAsync(string hostname = "www.microsoft.com", CancellationToken ct = default)
    {
        var servers = new List<(string Label, string Ip)>();
        var sysDns = FindPrimaryDnsServer();
        if (!string.IsNullOrWhiteSpace(sysDns))
            servers.Add(("Current System DNS", sysDns));
        servers.Add(("Cloudflare", "1.1.1.1"));
        servers.Add(("Google", "8.8.8.8"));
        servers.Add(("Quad9", "9.9.9.9"));

        var results = new List<DnsBenchmarkItem>();
        foreach (var (label, ip) in servers.DistinctBy(s => s.Ip))
        {
            ct.ThrowIfCancellationRequested();
            results.Add(await QueryUdpDnsLatencyAsync(label, ip, hostname, ct).ConfigureAwait(false));
        }
        return results.OrderBy(r => r.Succeeded ? r.ResolutionMs : double.MaxValue).ToList();
    }

    public static async Task<PortTestResult> TestTcpPortAsync(string host, int port, int timeoutMs = 3000, CancellationToken ct = default)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            using var client = new TcpClient();
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(timeoutMs);
            await client.ConnectAsync(host, port, cts.Token).ConfigureAwait(false);
            sw.Stop();
            return new PortTestResult(host, port, true, Math.Round(sw.Elapsed.TotalMilliseconds, 1), "Open / Reachable");
        }
        catch (OperationCanceledException)
        {
            return new PortTestResult(host, port, false, timeoutMs, "Timed out / Filtered");
        }
        catch (Exception ex)
        {
            return new PortTestResult(host, port, false, Math.Round(sw.Elapsed.TotalMilliseconds, 1), ex.Message);
        }
    }

    public async Task<IReadOnlyList<string>> FlushAndTuneStackAsync(bool includeWinsockReset, CancellationToken ct = default)
    {
        var log = new List<string>();
        _logger.Section("NET", "Flushing Caches & Verifying Healthy TCP Stack");

        var r1 = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("ipconfig.exe"), ["/flushdns"], 15_000, ct: ct).ConfigureAwait(false);
        log.Add(r1.ExitCode == 0 ? "[OK] DNS resolver cache flushed." : $"[WARN] flushdns exit {r1.ExitCode}");

        await ProcessRunner.RunAsync(ProcessRunner.System32Tool("arp.exe"), ["-d", "*"], 10_000, ct: ct).ConfigureAwait(false);
        await ProcessRunner.RunAsync(ProcessRunner.System32Tool("nbtstat.exe"), ["-R"], 10_000, ct: ct).ConfigureAwait(false);

        var r2 = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("netsh.exe"),
            ["int", "tcp", "set", "global", "autotuninglevel=normal"], 15_000, ct: ct).ConfigureAwait(false);
        log.Add(r2.ExitCode == 0 ? "[OK] TCP Auto-Tuning verified: normal." : $"[WARN] autotuninglevel exit {r2.ExitCode} (admin required)");

        var r3 = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("netsh.exe"),
            ["int", "tcp", "set", "global", "rss=enabled"], 15_000, ct: ct).ConfigureAwait(false);
        log.Add(r3.ExitCode == 0 ? "[OK] Receive-Side Scaling (RSS) verified: enabled." : $"[WARN] rss exit {r3.ExitCode} (admin required)");

        if (includeWinsockReset)
        {
            var r4 = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("netsh.exe"), ["winsock", "reset"], 20_000, ct: ct).ConfigureAwait(false);
            var r5 = await ProcessRunner.RunAsync(ProcessRunner.System32Tool("netsh.exe"), ["int", "ip", "reset"], 20_000, ct: ct).ConfigureAwait(false);
            var ok = r4.ExitCode == 0 && r5.ExitCode == 0;
            log.Add(ok
                ? $"[OK] Winsock ({r4.ExitCode}) & TCP/IP ({r5.ExitCode}) reset complete — REBOOT REQUIRED."
                : $"[WARN] Winsock ({r4.ExitCode}) & TCP/IP ({r5.ExitCode}) reset reported non-zero exit (admin required).");
        }

        foreach (var l in log) _logger.Info("NET", l);
        return log;
    }

    private static async Task<LatencyBenchmarkItem> PingTargetAsync(string label, string host, int count, CancellationToken ct)
    {
        var rtts = new List<double>();
        var sent = 0;
        using var ping = new Ping();

        for (var i = 0; i < count; i++)
        {
            ct.ThrowIfCancellationRequested();
            sent++;
            try
            {
                var reply = await ping.SendPingAsync(host, 1500).ConfigureAwait(false);
                if (reply.Status == IPStatus.Success)
                    rtts.Add(reply.RoundtripTime);
            }
            catch { }
        }

        if (rtts.Count == 0)
            return new LatencyBenchmarkItem(label, host, 0, 0, 0, 0, 100, sent, 0, CheckStatus.Fail);

        var avg = Math.Round(rtts.Average(), 1);
        var min = Math.Round(rtts.Min(), 1);
        var max = Math.Round(rtts.Max(), 1);
        double jitter = 0;
        if (rtts.Count > 1)
        {
            var diffs = new List<double>();
            for (var i = 1; i < rtts.Count; i++) diffs.Add(Math.Abs(rtts[i] - rtts[i - 1]));
            jitter = Math.Round(diffs.Average(), 1);
        }
        var loss = Math.Round(((sent - rtts.Count) * 100.0) / sent, 1);
        var status = loss > 0 || avg > 90 ? CheckStatus.Warn : (avg <= 35 && jitter <= 10 ? CheckStatus.Pass : CheckStatus.Info);
        return new LatencyBenchmarkItem(label, host, avg, min, max, jitter, loss, sent, rtts.Count, status);
    }

    private static async Task<DnsBenchmarkItem> QueryUdpDnsLatencyAsync(string label, string serverIp, string hostname, CancellationToken ct)
    {
        try
        {
            var query = BuildDnsAQuery(hostname);
            using var udp = new UdpClient();
            udp.Client.ReceiveTimeout = 2500;
            var endpoint = new IPEndPoint(IPAddress.Parse(serverIp), 53);

            var sw = Stopwatch.StartNew();
            await udp.SendAsync(query, query.Length, endpoint).ConfigureAwait(false);
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(2500);
            var recv = await udp.ReceiveAsync(cts.Token).ConfigureAwait(false);
            sw.Stop();

            var ok = recv.Buffer.Length >= 12
                     && recv.Buffer[0] == 0x12 && recv.Buffer[1] == 0x34
                     && (recv.Buffer[2] & 0x80) != 0
                     && (recv.Buffer[3] & 0x0F) == 0;
            return new DnsBenchmarkItem(label, serverIp, Math.Round(sw.Elapsed.TotalMilliseconds, 1), ok,
                ok ? $"{recv.Buffer.Length}B DNS reply" : "SERVFAIL / Refused");
        }
        catch
        {
            return new DnsBenchmarkItem(label, serverIp, 0, false, "Timeout / Blocked");
        }
    }

    private static byte[] BuildDnsAQuery(string hostname)
    {
        var ms = new List<byte>(64)
        {
            0x12, 0x34, // Transaction ID
            0x01, 0x00, // Standard query, recursion desired
            0x00, 0x01, // QDCOUNT = 1
            0x00, 0x00, // ANCOUNT = 0
            0x00, 0x00, // NSCOUNT = 0
            0x00, 0x00  // ARCOUNT = 0
        };
        foreach (var label in hostname.Trim('.').Split('.'))
        {
            var bytes = Encoding.ASCII.GetBytes(label);
            ms.Add((byte)bytes.Length);
            ms.AddRange(bytes);
        }
        ms.Add(0x00); // End of QNAME
        ms.Add(0x00); ms.Add(0x01); // QTYPE = A
        ms.Add(0x00); ms.Add(0x01); // QCLASS = IN
        return ms.ToArray();
    }

    private static string? FindDefaultGateway()
    {
        return NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().GatewayAddresses)
            .FirstOrDefault(g => g.Address.AddressFamily == AddressFamily.InterNetwork && !g.Address.Equals(IPAddress.Any))
            ?.Address.ToString();
    }

    private static string? FindPrimaryDnsServer()
    {
        return NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
            .SelectMany(n => n.GetIPProperties().DnsAddresses)
            .FirstOrDefault(d => d.AddressFamily == AddressFamily.InterNetwork)?.ToString();
    }

    private static string ExtractNetshSetting(string output, string pattern)
    {
        var m = Regex.Match(output ?? "", pattern, RegexOptions.IgnoreCase);
        return m.Success ? m.Groups[1].Value.Trim() : "Unknown";
    }
}
