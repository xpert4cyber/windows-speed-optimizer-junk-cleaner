namespace Wsoc.Core.Models;

public enum LogLevel
{
    Info,
    Ok,
    Warn,
    Error,
    DryRun,
    Skip,
    Blocked,
    Section
}

public enum RiskLevel
{
    ZeroRisk,
    LowRisk,
    HardwareAware,
    AdvisoryOnly,
    RequiresReboot,
    Elevated
}

public enum ModuleCategory
{
    Cleaner,
    Optimizer,
    Diagnostics,
    Gaming,
    Security,
    Repair
}

public enum CheckStatus
{
    Pass,
    Warn,
    Fail,
    Info,
    NotApplicable
}

public sealed record LogEntry(
    DateTime Timestamp,
    LogLevel Level,
    string Module,
    string Message)
{
    public string FormattedLine =>
        $"[{Timestamp:HH:mm:ss}] [{Level.ToString().ToUpperInvariant()}] {(string.IsNullOrEmpty(Module) ? "" : $"[{Module}] ")}{Message}";
}

public sealed record WsocModuleDescriptor(
    string Id,
    string Name,
    ModuleCategory Category,
    RiskLevel Risk,
    bool Reversible,
    bool RequiresAdmin,
    bool SupportsDryRun,
    string Summary,
    string SafetyGuard,
    bool DefaultSelected = true,
    int EstimatedSeconds = 3);

public sealed record DriveHealthInfo(
    string Root,
    string Label,
    string FileSystem,
    double TotalGb,
    double FreeGb,
    double FreePercent,
    bool IsLowSpace);

public sealed record PhysicalDiskInfo(
    string FriendlyName,
    string MediaType,
    string HealthStatus,
    string OperationalStatus,
    double SizeGb,
    string BusType);

public sealed record SystemSnapshot(
    string OsName,
    string OsBuild,
    string DisplayVersion,
    string Architecture,
    string HostName,
    string CpuName,
    int LogicalCores,
    double TotalRamGb,
    double AvailableRamGb,
    double RamUsedPercent,
    string GpuName,
    string GpuDriverVersion,
    string GpuDriverDate,
    double GpuVramGb,
    bool IsLaptop,
    bool OnAcPower,
    int? BatteryPercent,
    string PowerRole,
    string ActivePowerPlanGuid,
    string ActivePowerPlanName,
    bool PendingReboot,
    string[] PendingRebootReasons,
    TimeSpan Uptime,
    bool IsAdmin,
    bool TrimEnabled,
    string WsocBaseDir,
    IReadOnlyList<DriveHealthInfo> Drives,
    IReadOnlyList<PhysicalDiskInfo> PhysicalDisks,
    DateTime CapturedAt);

public sealed record CleanupTargetResult(
    string ModuleId,
    string Label,
    string Path,
    long BytesProcessed,
    int FileCount,
    int SkippedCount,
    bool WasDryRun,
    bool WasBlocked,
    string StatusMessage)
{
    public double Megabytes => Math.Round(BytesProcessed / (1024d * 1024d), 2);
}

public sealed record ModuleExecutionResult(
    string ModuleId,
    string ModuleName,
    bool Succeeded,
    bool WasDryRun,
    long BytesAffected,
    int ItemsAffected,
    int SkippedCount,
    TimeSpan Duration,
    string Summary,
    IReadOnlyList<string> Details)
{
    public double Megabytes => Math.Round(BytesAffected / (1024d * 1024d), 2);
}

public sealed record RunOptions(
    bool DryRun = false,
    bool IncludeDevCaches = false,
    bool AllowDisableHibernationDesktop = false,
    bool CreateRestorePoint = true,
    bool Silent = false,
    CancellationToken CancellationToken = default);

public sealed record RegistryBackupEntry(
    string HivePath,
    string Name,
    string Existed,
    string Type,
    string Value);

public sealed record BackupStateMetadata(
    string CreatedAt,
    string PowerPlanGuid,
    string PowerPlanName,
    string FsutilMemoryUsage,
    string FsutilDisableLastAccess,
    string FsutilDisable8dot3,
    string? WsocVersion = "3.0.0",
    string? Reason = null);

public sealed record BackupRecord(
    string DirectoryPath,
    string Name,
    DateTime CreatedAt,
    int RegistryEntryCount,
    string PowerPlanGuid,
    string PowerPlanName,
    string Reason,
    IReadOnlyList<RegistryBackupEntry> RegistryEntries,
    BackupStateMetadata? Metadata);

public sealed record RestorePointInfo(
    uint SequenceNumber,
    string Description,
    string CreationTime,
    string RestorePointType);

public sealed record ScoreCard(
    int OverallScore,
    int PerformanceScore,
    int CleanlinessScore,
    int SecurityScore,
    int GamingReadyScore,
    string Grade,
    string Summary);

public sealed record DisplayModeCheck(
    string DeviceName,
    string MonitorName,
    int Width,
    int Height,
    int CurrentRefreshHz,
    int MaxSupportedRefreshHz,
    bool IsOptimal);

public sealed record GamingSettingItem(
    string Id,
    string Title,
    string Category,
    string CurrentState,
    string RecommendedState,
    CheckStatus Status,
    RiskLevel Risk,
    bool IsRevertible,
    bool RequiresRestart,
    bool CanAutoApply,
    string Description,
    string SafetyNote);

public sealed record GamingRuntimeItem(
    string Name,
    string Category,
    string WingetId,
    bool IsInstalled,
    string InstalledVersion,
    string OfficialUrl);

public sealed record BackgroundProcessHog(
    int Pid,
    string Name,
    double MemoryMb,
    double CpuSeconds,
    bool IsProtected,
    string Advice);

public sealed record ShaderCacheInfo(
    string Vendor,
    string Path,
    double TotalMb,
    double Stale30DayMb,
    int StaleFileCount);

public sealed record GamingAssessment(
    int ReadinessScore,
    bool GameModeEnabled,
    bool GameDvrDisabled,
    bool HagsEnabled,
    bool WindowedOptEnabled,
    bool VrrEnabled,
    bool Tpm2Ready,
    bool SecureBootEnabled,
    bool UefiMode,
    bool VbsHvciEnabled,
    string WindowsBuild,
    IReadOnlyList<DisplayModeCheck> Displays,
    IReadOnlyList<GamingSettingItem> Settings,
    IReadOnlyList<GamingRuntimeItem> Runtimes,
    IReadOnlyList<ShaderCacheInfo> ShaderCaches,
    IReadOnlyList<BackgroundProcessHog> BackgroundHogs,
    DateTime AssessedAt);

public sealed record DriverRecord(
    string DeviceName,
    string DeviceClass,
    string Manufacturer,
    string Provider,
    string DriverVersion,
    string DriverDate,
    int AgeDays,
    bool IsSigned,
    string Signer,
    string InfName,
    string HardwareId,
    int ProblemCode,
    bool NeedsAttention,
    string AttentionReason);

public sealed record WindowsUpdateDriverItem(
    string UpdateId,
    string Title,
    string DriverClass,
    string DriverModel,
    string DriverVerDate,
    double MaxSizeMb,
    bool IsMandatory);

public sealed record DriverVendorPortal(
    string Vendor,
    string DetectedGpu,
    string OfficialDownloadUrl,
    string OfficialAppName,
    string WingetId,
    bool IsAppInstalled);

public sealed record DriverStorePackage(
    string PublishedName,
    string OriginalName,
    string ProviderName,
    string ClassName,
    string DriverVersion,
    string Date);

public sealed record DriverAuditResult(
    IReadOnlyList<DriverRecord> Drivers,
    IReadOnlyList<DriverVendorPortal> VendorPortals,
    IReadOnlyList<DriverStorePackage> OemPackages,
    IReadOnlyList<WindowsUpdateDriverItem> AvailableWindowsUpdates,
    bool WindowsUpdateScanPerformed,
    string WindowsUpdateScanStatus,
    DateTime ScannedAt);

public sealed record SecurityFinding(
    string Id,
    string Category,
    string Control,
    CheckStatus Status,
    string CurrentValue,
    string RecommendedValue,
    string BenchmarkRef,
    string Impact,
    string Remediation,
    string? SettingsUri);

public sealed record ListeningPortInfo(
    string Protocol,
    string LocalAddress,
    int Port,
    int Pid,
    string ProcessName,
    string ExecutablePath,
    string SignatureStatus,
    string Publisher,
    bool IsRisky);

public sealed record StartupEntryInfo(
    string Id,
    string Name,
    string Command,
    string ExecutablePath,
    string Location,
    string Scope,
    bool IsEnabled,
    string SignatureStatus,
    string Publisher,
    bool IsSuspiciousPath);

public sealed record SecurityAuditResult(
    int SecurityScore,
    string PostureGrade,
    IReadOnlyList<SecurityFinding> Findings,
    IReadOnlyList<ListeningPortInfo> ListeningPorts,
    IReadOnlyList<StartupEntryInfo> StartupEntries,
    IReadOnlyList<string> CustomHostsEntries,
    DateTime AuditedAt);

public sealed record NetworkAdapterInfo(
    string Name,
    string Description,
    string InterfaceType,
    string Status,
    double LinkSpeedMbps,
    string MacAddress,
    string Ipv4Address,
    string Ipv6Address,
    string Gateway,
    string DnsServers,
    bool DhcpEnabled,
    int Mtu,
    bool IsWireless);

public sealed record LatencyBenchmarkItem(
    string Label,
    string Target,
    double AvgMs,
    double MinMs,
    double MaxMs,
    double JitterMs,
    double PacketLossPercent,
    int Sent,
    int Received,
    CheckStatus Status);

public sealed record DnsBenchmarkItem(
    string Label,
    string ServerIp,
    double ResolutionMs,
    bool Succeeded,
    string SampleResult);

public sealed record PortTestResult(
    string Host,
    int Port,
    bool Reachable,
    double LatencyMs,
    string StatusMessage);

public sealed record NetworkOverview(
    IReadOnlyList<NetworkAdapterInfo> Adapters,
    string TcpAutoTuning,
    string TcpRss,
    string PrimaryAdapterType,
    bool IsHealthy,
    DateTime CapturedAt);

public sealed record WsocEnterpriseReport(
    string ReportId,
    string ToolVersion,
    DateTime GeneratedAt,
    SystemSnapshot System,
    ScoreCard Scores,
    IReadOnlyList<ModuleExecutionResult>? ModuleResults,
    GamingAssessment? Gaming,
    DriverAuditResult? Drivers,
    SecurityAuditResult? Security,
    NetworkOverview? Network,
    IReadOnlyList<LatencyBenchmarkItem>? LatencyBench,
    IReadOnlyList<DnsBenchmarkItem>? DnsBench,
    IReadOnlyList<LogEntry> RecentLogs);

// --- Windows Logs Manager Models ---
public sealed record WindowsEventLogInfo(
    string LogName,
    string LogType,
    bool IsEnabled,
    long RecordCount,
    double SizeMb,
    double MaxSizeMb,
    string LogMode,
    bool IsCriticalCore,
    string Category,
    bool IsClassicLog = false);

public sealed record DiskLogFileInfo(
    string FileName,
    string SourceApp,
    string FullPath,
    double SizeMb,
    DateTime LastModified,
    bool IsSafeToClean);

public sealed record LogsScanSummary(
    IReadOnlyList<WindowsEventLogInfo> EventLogs,
    IReadOnlyList<DiskLogFileInfo> ThirdPartyLogFiles,
    int TotalEventLogs,
    int EnabledEventLogs,
    int DisabledEventLogs,
    double TotalEventLogMb,
    int OversizedEventLogCount,
    double TotalDiskLogFilesMb,
    DateTime ScannedAt);

public sealed record EnabledLogsBackupSnapshot(
    string CreatedAt,
    string Reason,
    IReadOnlyList<string> EnabledLogNames);

public sealed record BulkLogOperationResult(
    int TotalRequested,
    int SucceededCount,
    int SkippedProtectedCount,
    int SkippedAlreadyStateCount,
    int FailedCount,
    double FreedMb,
    bool WasDryRun,
    string? BackupFilePath,
    string Summary,
    IReadOnlyList<string> Details,
    int SkippedClassicCount = 0);

public sealed record TaskProgressReport(
    int Percent,
    string Stage,
    string? Detail = null);

public static class TimeEstimateHelper
{
    public static string FormatDuration(TimeSpan ts)
    {
        if (ts.TotalSeconds < 0) ts = TimeSpan.Zero;
        return ts.TotalHours >= 1
            ? $"{(int)ts.TotalHours}:{ts.Minutes:D2}:{ts.Seconds:D2}"
            : $"{ts.Minutes:D2}:{ts.Seconds:D2}";
    }

    public static string FormatCompactEstimate(int seconds)
    {
        if (seconds <= 0) return "Calculating...";
        if (seconds < 60) return $"~{seconds}s";
        var mins = seconds / 60;
        var rem = seconds % 60;
        return rem >= 15 ? $"~{mins}m {rem}s" : $"~{mins}m";
    }

    public static TimeSpan? ComputeEtaRemaining(TimeSpan elapsed, int nominalTotalSeconds, int percent)
    {
        if (percent >= 100) return TimeSpan.Zero;
        if (percent >= 8 && elapsed.TotalSeconds >= 1.5)
        {
            var observedTotal = elapsed.TotalSeconds / (percent / 100d);
            var blendedTotal = nominalTotalSeconds > 0
                ? (observedTotal * 0.7) + (nominalTotalSeconds * 0.3)
                : observedTotal;
            var remain = Math.Max(0, blendedTotal - elapsed.TotalSeconds);
            return TimeSpan.FromSeconds(remain);
        }
        if (nominalTotalSeconds > 0)
        {
            var remain = Math.Max(1, nominalTotalSeconds - elapsed.TotalSeconds);
            return TimeSpan.FromSeconds(remain);
        }
        return null;
    }
}

// --- Slow-System Bottleneck & Full System Scan Models ---
public sealed record SystemBottleneck(
    string Id,
    string Severity,
    string Area,
    string Issue,
    string CurrentValue,
    string Recommendation,
    string TargetPage);

public sealed record FullSystemScanResult(
    SystemSnapshot Snapshot,
    ScoreCard Scores,
    IReadOnlyList<SystemBottleneck> Bottlenecks,
    IReadOnlyList<ModuleExecutionResult> JunkResults,
    IReadOnlyList<ModuleExecutionResult> OptimizerResults,
    long ReclaimableJunkBytes,
    GamingAssessment Gaming,
    DriverAuditResult Drivers,
    SecurityAuditResult Security,
    LogsScanSummary Logs,
    NetworkOverview Network,
    DateTime CompletedAt);

// --- Lynis-Style Windows Hardening Action Models ---
public sealed record HardeningActionItem(
    string Id,
    string ControlId,
    string Category,
    string Title,
    string BenchmarkRef,
    RiskLevel Risk,
    bool IsAlreadyHardened,
    bool DefaultSelected,
    bool RequiresReboot,
    string CurrentState,
    string TargetState,
    string Impact,
    string RollbackNote);

// --- Full All-Drives Deep Scanner Models (Uncapped, Installed-App Mapped) ---
public sealed record InstalledAppEntry(
    string DisplayName,
    string Publisher,
    string InstallLocation);

public sealed record DeepJunkItem(
    string Category,
    string FileName,
    string FullPath,
    string DriveRoot,
    double SizeMb,
    DateTime LastModified,
    string SafetyTier, // SAFE, REVIEW, PROTECTED
    bool IsSafeToClean,
    string Reason);

public sealed record DeepDriveScanResult(
    IReadOnlyList<string> DrivesScanned,
    long DirectoriesScanned,
    long FilesInspected,
    long InaccessibleOrSkipped,
    long ReparseOrCloudSkipped,
    IReadOnlyList<InstalledAppEntry> InstalledApps,
    IReadOnlyList<DiskLogFileInfo> AllAppAndOsLogs,
    IReadOnlyList<DeepJunkItem> JunkCandidates,
    double TotalLogsMb,
    double TotalSafeLogsMb,
    double TotalSafeJunkMb,
    double TotalReviewJunkMb,
    int DistinctAppsWithLogs,
    TimeSpan Duration,
    DateTime ScannedAt,
    bool WasCancelled);

// --- RAM Cleaner & Memory Intelligence Models ---
public sealed record RamMemorySnapshot(
    double TotalPhysMb,
    double UsedPhysMb,
    double AvailablePhysMb,
    double UsedPercent,
    double SystemCacheMb,
    double CommitTotalMb,
    double CommitLimitMb,
    double CommitPeakMb,
    double KernelTotalMb,
    double KernelPagedMb,
    double KernelNonPagedMb,
    long PageSizeBytes,
    int ProcessCount,
    int ThreadCount,
    int HandleCount,
    DateTime CapturedAt);

public sealed record RamProcessEntry(
    int Pid,
    string Name,
    double WorkingSetMb,
    double PrivateMb,
    bool IsProtected,
    bool IsForeground,
    string ProtectionReason);

public sealed record RamStrategyDescriptor(
    string Id,
    string Name,
    RiskLevel Risk,
    bool RequiresAdmin,
    bool DefaultSelected,
    int EstimatedSeconds,
    string Summary,
    string SafetyNote);

public sealed record RamStrategyResult(
    string Id,
    string Name,
    bool Succeeded,
    bool Skipped,
    bool WasDryRun,
    string Summary,
    double EstimatedOrFreedMb);

public sealed record RamCleanResult(
    RamMemorySnapshot Before,
    RamMemorySnapshot After,
    double FreedPhysMb,
    double FreedCacheMb,
    double FreedPercentOfTotal,
    int TrimmedProcesses,
    int SkippedProcesses,
    bool WasDryRun,
    bool HasKernelPrivilege,
    IReadOnlyList<RamStrategyResult> StrategyResults,
    TimeSpan Duration,
    DateTime CompletedAt);

// --- Enterprise Windows DFIR / SOC Telemetry Logging Models ---
public sealed record EnterpriseLoggingOptions(
    bool AutoEnableOperationalAdmin = true,
    bool InstallSysmon = false,
    bool EnableRetentionMode = false,
    bool CompactLogSizing = false);

public sealed record EnterpriseLoggingStatus(
    string OverallState, // ACTIVE, PARTIAL, OFF
    int EnabledSampleChannels,
    int TotalSampleChannels,
    bool CmdLineLoggingEnabled,
    bool PowerShellScriptBlockEnabled,
    bool PowerShellModuleEnabled,
    bool PowerShellTranscriptionEnabled,
    bool FirewallLoggingEnabled,
    bool RdpLoggingEnabled,
    bool SysmonInstalled,
    bool WecsvcRunning,
    bool AppIdSvcRunning,
    bool HasRollbackBackup,
    string? BackupPath,
    DateTime CheckedAt);

public sealed record EnterpriseLoggingResult(
    bool WasEnableAction,
    bool WasDryRun,
    int SucceededSteps,
    int SkippedSteps,
    int FailedSteps,
    string Summary,
    IReadOnlyList<string> Details,
    EnterpriseLoggingStatus StatusAfter,
    TimeSpan Duration);

