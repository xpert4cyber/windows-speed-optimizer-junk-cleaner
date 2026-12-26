using Wsoc.Core.Models;

namespace Wsoc.Core.Telemetry;

public static class ScoringEngine
{
    public static ScoreCard Compute(
        SystemSnapshot snapshot,
        long estimatedReclaimableBytes = 0,
        GamingAssessment? gaming = null,
        SecurityAuditResult? security = null)
    {
        // 1. Performance Score (0-100)
        var perf = 85;
        if (!snapshot.TrimEnabled) perf -= 15;
        if (snapshot.PendingReboot) perf -= 10;
        if (snapshot.RamUsedPercent > 90) perf -= 18;
        else if (snapshot.RamUsedPercent > 80) perf -= 8;
        var lowDrives = snapshot.Drives.Count(d => d.IsLowSpace);
        perf -= lowDrives * 12;
        if (snapshot.PhysicalDisks.Any(d => !d.HealthStatus.Equals("Healthy", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrEmpty(d.HealthStatus)))
            perf -= 20;
        if (snapshot.Uptime.TotalDays > 14) perf -= 5;
        if (!snapshot.IsLaptop && (snapshot.ActivePowerPlanName.Contains("Ultimate", StringComparison.OrdinalIgnoreCase) ||
                                   snapshot.ActivePowerPlanName.Contains("High", StringComparison.OrdinalIgnoreCase)))
            perf += 10;
        else if (snapshot.IsLaptop && snapshot.ActivePowerPlanName.Contains("Balanced", StringComparison.OrdinalIgnoreCase))
            perf += 8;
        perf = Math.Clamp(perf, 10, 100);

        // 2. Cleanliness Score (0-100)
        var reclaimMb = estimatedReclaimableBytes / (1024d * 1024d);
        var clean = reclaimMb switch
        {
            <= 100 => 98,
            <= 500 => 90,
            <= 1500 => 80,
            <= 4096 => 68,
            <= 10240 => 54,
            _ => 40
        };
        if (lowDrives > 0) clean = Math.Max(25, clean - (lowDrives * 10));

        // 3. Security / SOC Score (0-100)
        var sec = security?.SecurityScore ?? 78;

        // 4. Gaming Ready Score (0-100)
        var game = gaming?.ReadinessScore ?? EstimateBaselineGaming(snapshot);

        var overall = (int)Math.Round(perf * 0.28 + clean * 0.22 + sec * 0.28 + game * 0.22);
        overall = Math.Clamp(overall, 0, 100);

        var grade = overall switch
        {
            >= 90 => "A+",
            >= 82 => "A",
            >= 74 => "B+",
            >= 66 => "B",
            >= 55 => "C",
            _ => "D"
        };

        var summary = overall switch
        {
            >= 90 => "Enterprise-grade healthy workstation — optimal speed, clean storage, strong SOC posture.",
            >= 75 => "Healthy Windows configuration with minor tuning or cleanup opportunities available.",
            >= 60 => "Moderate optimization headroom detected — review Dry-Run scan, Gaming Ready, and SOC checks.",
            _ => "Action recommended — low disk slack, pending updates, security gaps, or heavy cache bloat found."
        };

        return new ScoreCard(overall, perf, clean, sec, game, grade, summary);
    }

    private static int EstimateBaselineGaming(SystemSnapshot snapshot)
    {
        var score = 70;
        if (snapshot.Drives.Any(d => d.Root.StartsWith("C:", StringComparison.OrdinalIgnoreCase) && !d.IsLowSpace))
            score += 8;
        if (snapshot.TrimEnabled) score += 6;
        if (snapshot.GpuVramGb >= 6) score += 8;
        if (snapshot.TotalRamGb >= 15) score += 6;
        if (snapshot.PendingReboot) score -= 8;
        return Math.Clamp(score, 20, 100);
    }
}
