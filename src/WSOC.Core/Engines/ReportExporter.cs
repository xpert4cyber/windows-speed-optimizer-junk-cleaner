using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Wsoc.Core.Models;

namespace Wsoc.Core.Engines;

/// <summary>
/// Exports tamper-evident Enterprise Compliance Reports in JSON, standalone HTML, and CSV formats
/// with an embedded SHA-256 integrity hash.
/// </summary>
public static class ReportExporter
{
    public static async Task<(string FilePath, string Sha256)> ExportJsonAsync(WsocEnterpriseReport report, string outputPath, CancellationToken ct = default)
    {
        EnsureParentDir(outputPath);
        var json = JsonSerializer.Serialize(report, new JsonSerializerOptions { WriteIndented = true });
        await File.WriteAllTextAsync(outputPath, json, Encoding.UTF8, ct).ConfigureAwait(false);
        return (outputPath, ComputeSha256(outputPath));
    }

    public static async Task<(string FilePath, string Sha256)> ExportCsvAsync(WsocEnterpriseReport report, string outputPath, CancellationToken ct = default)
    {
        EnsureParentDir(outputPath);
        var sb = new StringBuilder();
        sb.AppendLine("Section,Item,StatusOrValue,Details");
        sb.AppendLine($"System,OS,\"{Esc(report.System.OsName)} (Build {Esc(report.System.OsBuild)})\",\"{Esc(report.System.HostName)}\"");
        sb.AppendLine($"System,CPU,\"{Esc(report.System.CpuName)}\",\"{report.System.LogicalCores} logical cores\"");
        sb.AppendLine($"System,RAM,\"{report.System.TotalRamGb:N1} GB\",\"{report.System.RamUsedPercent:N1}% used\"");
        sb.AppendLine($"System,GPU,\"{Esc(report.System.GpuName)}\",\"Driver {Esc(report.System.GpuDriverVersion)} ({Esc(report.System.GpuDriverDate)})\"");
        sb.AppendLine($"Score,Overall,{report.Scores.OverallScore}/100,\"Grade {report.Scores.Grade}\"");
        sb.AppendLine($"Score,Performance,{report.Scores.PerformanceScore}/100,\"\"");
        sb.AppendLine($"Score,Cleanliness,{report.Scores.CleanlinessScore}/100,\"\"");
        sb.AppendLine($"Score,Security/SOC,{report.Scores.SecurityScore}/100,\"\"");
        sb.AppendLine($"Score,GamingReady,{report.Scores.GamingReadyScore}/100,\"\"");

        foreach (var d in report.System.Drives)
            sb.AppendLine($"Drive,{Esc(d.Root)},\"{d.FreePercent:N1}% free\",\"{d.FreeGb:N1} / {d.TotalGb:N1} GB ({d.FileSystem})\"");

        if (report.ModuleResults is not null)
            foreach (var m in report.ModuleResults)
                sb.AppendLine($"Module,{Esc(m.ModuleId)},\"{(m.Succeeded ? "OK" : "WARN")}\",\"{Esc(m.Summary)}\"");

        if (report.Security is not null)
            foreach (var f in report.Security.Findings)
                sb.AppendLine($"SOC,{Esc(f.Control)},\"{f.Status}\",\"{Esc(f.CurrentValue)} | {Esc(f.BenchmarkRef)}\"");

        if (report.Gaming is not null)
            foreach (var g in report.Gaming.Settings)
                sb.AppendLine($"Gaming,{Esc(g.Title)},\"{g.Status}\",\"{Esc(g.CurrentState)}\"");

        await File.WriteAllTextAsync(outputPath, sb.ToString(), Encoding.UTF8, ct).ConfigureAwait(false);
        return (outputPath, ComputeSha256(outputPath));
    }

    public static async Task<(string FilePath, string Sha256)> ExportHtmlAsync(WsocEnterpriseReport report, string outputPath, CancellationToken ct = default)
    {
        EnsureParentDir(outputPath);
        var html = BuildHtml(report);
        await File.WriteAllTextAsync(outputPath, html, Encoding.UTF8, ct).ConfigureAwait(false);
        return (outputPath, ComputeSha256(outputPath));
    }

    public static string ComputeSha256(string filePath)
    {
        using var sha = SHA256.Create();
        using var fs = File.OpenRead(filePath);
        return Convert.ToHexString(sha.ComputeHash(fs));
    }

    private static string BuildHtml(WsocEnterpriseReport r)
    {
        var sb = new StringBuilder();
        sb.AppendLine("<!DOCTYPE html><html lang=\"en\"><head><meta charset=\"UTF-8\">");
        sb.AppendLine("<meta name=\"viewport\" content=\"width=device-width,initial-scale=1\">");
        sb.AppendLine($"<title>WSOC v{H(r.ToolVersion)} Enterprise Audit Report — {H(r.System.HostName)}</title>");
        sb.AppendLine("<style>");
        sb.AppendLine("body{margin:0;background:#050914;color:#e2e8f0;font-family:'Segoe UI',system-ui,sans-serif;line-height:1.5}");
        sb.AppendLine(".wrap{max-width:1100px;margin:0 auto;padding:32px 20px}");
        sb.AppendLine(".hdr{background:linear-gradient(135deg,#091429,#0d203d);border:1px solid #1e3a5f;border-radius:16px;padding:28px;margin-bottom:24px}");
        sb.AppendLine("h1{margin:0 0 8px;font-size:26px;color:#f8fafc}h2{margin:28px 0 12px;font-size:18px;color:#38bdf8;border-bottom:1px solid #1e293b;padding-bottom:6px}");
        sb.AppendLine(".meta{color:#94a3b8;font-size:13px}.grid{display:grid;grid-template-columns:repeat(auto-fit,minmax(170px,1fr));gap:14px;margin:20px 0}");
        sb.AppendLine(".card{background:#0b1426;border:1px solid #1e3a5f;border-radius:12px;padding:18px;text-align:center}");
        sb.AppendLine(".score{font-size:34px;font-weight:800;color:#34d399}.lbl{font-size:12px;color:#94a3b8;text-transform:uppercase;letter-spacing:.08em}");
        sb.AppendLine("table{width:100%;border-collapse:collapse;background:#0b1426;border:1px solid #1e293b;border-radius:10px;overflow:hidden;font-size:13px}");
        sb.AppendLine("th,td{padding:10px 12px;border-bottom:1px solid #17253d;text-align:left;vertical-align:top}th{background:#0f1d35;color:#7dd3fc;font-weight:600}");
        sb.AppendLine(".pass{color:#34d399;font-weight:700}.warn{color:#fbbf24;font-weight:700}.fail{color:#f87171;font-weight:700}.info{color:#38bdf8;font-weight:700}");
        sb.AppendLine(".foot{margin-top:32px;color:#64748b;font-size:12px;text-align:center}</style></head><body><div class=\"wrap\">");

        sb.AppendLine("<div class=\"hdr\">");
        sb.AppendLine($"<h1>WSOC v{H(r.ToolVersion)} Enterprise Compliance &amp; System Report</h1>");
        sb.AppendLine($"<div class=\"meta\">Host: <strong>{H(r.System.HostName)}</strong> &bull; OS: {H(r.System.OsName)} (Build {H(r.System.OsBuild)}) &bull; Role: {H(r.System.PowerRole)} &bull; Generated: {r.GeneratedAt:yyyy-MM-dd HH:mm:ss} &bull; Report ID: {H(r.ReportId)}</div>");
        sb.AppendLine("</div>");

        sb.AppendLine("<div class=\"grid\">");
        Card(sb, "Overall Grade", $"{r.Scores.OverallScore}/100 ({r.Scores.Grade})");
        Card(sb, "Performance", $"{r.Scores.PerformanceScore}/100");
        Card(sb, "Cleanliness", $"{r.Scores.CleanlinessScore}/100");
        Card(sb, "SOC Security", $"{r.Scores.SecurityScore}/100");
        Card(sb, "Gaming Ready", $"{r.Scores.GamingReadyScore}/100");
        sb.AppendLine("</div>");

        sb.AppendLine("<h2>Hardware &amp; Storage Telemetry</h2><table><tr><th>Component</th><th>Details</th></tr>");
        Row(sb, "CPU", $"{r.System.CpuName} ({r.System.LogicalCores} cores)");
        Row(sb, "RAM", $"{r.System.TotalRamGb:N1} GB total ({r.System.RamUsedPercent:N1}% used)");
        Row(sb, "GPU", $"{r.System.GpuName} — Driver {r.System.GpuDriverVersion} ({r.System.GpuDriverDate})");
        Row(sb, "Power Plan", $"{r.System.ActivePowerPlanName}");
        Row(sb, "SSD TRIM / Reboot", $"TRIM={(r.System.TrimEnabled ? "Enabled" : "Check")} | Pending Reboot={(r.System.PendingReboot ? "YES" : "No")}");
        foreach (var d in r.System.Drives)
            Row(sb, $"Drive {d.Root} ({d.FileSystem})", $"{d.FreeGb:N1} GB free / {d.TotalGb:N1} GB ({d.FreePercent:N1}% free){(d.IsLowSpace ? " — LOW SPACE ALERT" : "")}");
        sb.AppendLine("</table>");

        if (r.ModuleResults is { Count: > 0 })
        {
            sb.AppendLine("<h2>Junk Cleaner &amp; Performance Engine Summary</h2><table><tr><th>Code</th><th>Module</th><th>Mode</th><th>Result</th></tr>");
            foreach (var m in r.ModuleResults)
                sb.AppendLine($"<tr><td><strong>{H(m.ModuleId)}</strong></td><td>{H(m.ModuleName)}</td><td>{(m.WasDryRun ? "Dry-Run" : "Applied")}</td><td>{H(m.Summary)}</td></tr>");
            sb.AppendLine("</table>");
        }

        if (r.Security is not null)
        {
            sb.AppendLine($"<h2>SOC &amp; Cybersecurity Posture ({r.Security.SecurityScore}/100 — {H(r.Security.PostureGrade)})</h2><table><tr><th>Control</th><th>Status</th><th>Current</th><th>Benchmark</th></tr>");
            foreach (var f in r.Security.Findings)
                sb.AppendLine($"<tr><td>{H(f.Control)}</td><td class=\"{f.Status.ToString().ToLowerInvariant()}\">{f.Status}</td><td>{H(f.CurrentValue)}</td><td>{H(f.BenchmarkRef)}</td></tr>");
            sb.AppendLine("</table>");
        }

        if (r.Gaming is not null)
        {
            sb.AppendLine($"<h2>Gaming Readiness ({r.Gaming.ReadinessScore}/100)</h2><table><tr><th>Setting</th><th>Status</th><th>Current</th><th>Notes</th></tr>");
            foreach (var g in r.Gaming.Settings)
                sb.AppendLine($"<tr><td>{H(g.Title)}</td><td class=\"{g.Status.ToString().ToLowerInvariant()}\">{g.Status}</td><td>{H(g.CurrentState)}</td><td>{H(g.SafetyNote)}</td></tr>");
            sb.AppendLine("</table>");
        }

        if (r.LatencyBench is { Count: > 0 })
        {
            sb.AppendLine("<h2>Network Latency Benchmark</h2><table><tr><th>Target</th><th>Avg</th><th>Min/Max</th><th>Jitter</th><th>Loss</th></tr>");
            foreach (var l in r.LatencyBench)
                sb.AppendLine($"<tr><td>{H(l.Label)} ({H(l.Target)})</td><td>{l.AvgMs:N1} ms</td><td>{l.MinMs:N1} / {l.MaxMs:N1} ms</td><td>{l.JitterMs:N1} ms</td><td>{l.PacketLossPercent:N0}%</td></tr>");
            sb.AppendLine("</table>");
        }

        sb.AppendLine($"<div class=\"foot\">Generated offline with zero telemetry by WSOC Enterprise v{H(r.ToolVersion)} (Xpert4Cyber &bull; MIT Open Source) &bull; https://www.wsoctool.com/</div>");
        sb.AppendLine("</div></body></html>");
        return sb.ToString();
    }

    private static void Card(StringBuilder sb, string label, string val) =>
        sb.AppendLine($"<div class=\"card\"><div class=\"lbl\">{H(label)}</div><div class=\"score\">{H(val)}</div></div>");

    private static void Row(StringBuilder sb, string k, string v) =>
        sb.AppendLine($"<tr><th>{H(k)}</th><td>{H(v)}</td></tr>");

    private static string H(string s) => WebUtility.HtmlEncode(s ?? "");
    private static string Esc(string s) => (s ?? "").Replace("\"", "\"\"");

    private static void EnsureParentDir(string outputPath)
    {
        var dir = Path.GetDirectoryName(outputPath);
        if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
    }
}
