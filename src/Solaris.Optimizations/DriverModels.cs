using System;
using System.Collections.Generic;

namespace Solaris.Optimizations;

public enum DriverStatus
{
    Updated,
    UpdateAvailable,
    MissingDriver,
    Problem,
    UnknownDevice,
    CannotVerify,
    OptionalDriver
}

public sealed record DriverDeviceInfo(
    string InstanceId,
    string Name,
    string Manufacturer,
    string Model,
    string Category,
    string ClassGuid,
    string[] HardwareIds,
    string[] CompatibleIds,
    string DriverVersion,
    string DriverDate,
    string Provider,
    string InfName,
    string Signer,
    bool IsSigned,
    string DeviceState,
    int ProblemCode,
    string WindowsCompatibility,
    DriverStatus Status,
    string StatusDetail,
    string? OfficialSupportUrl,
    bool IsCriticalCategory);

public sealed record DriverUpdateCandidate(
    string Id,
    string DeviceName,
    string Manufacturer,
    string InstalledVersion,
    string AvailableVersion,
    string PublishedDate,
    string DownloadSizeText,
    string Source,
    string Compatibility,
    string StatusText,
    bool IsCompatible,
    bool IsSigned,
    bool RequiresReboot,
    bool IsCriticalCategory,
    string? OfficialUrl,
    string? UpdateId,
    DriverDeviceInfo? Device);

public sealed record DriverScanSummary(
    DateTime ScannedAt,
    List<DriverDeviceInfo> Devices,
    List<DriverUpdateCandidate> Updates,
    bool WindowsUpdateQueried,
    string WindowsUpdateNote,
    int UpdatedCount,
    int UpdateAvailableCount,
    int MissingCount,
    int ProblemCount,
    int UnknownCount,
    int CannotVerifyCount,
    int OptionalCount);

public sealed class DriverBackupEntry
{
    public string InfName { get; set; } = "";
    public string ExportedSubfolder { get; set; } = "";
    public string DeviceName { get; set; } = "";
    public string Category { get; set; } = "";
    public string Manufacturer { get; set; } = "";
    public string Provider { get; set; } = "";
    public string DriverVersion { get; set; } = "";
    public string DriverDate { get; set; } = "";
    public string[] HardwareIds { get; set; } = Array.Empty<string>();
    public string[] CompatibleIds { get; set; } = Array.Empty<string>();
    public long TotalBytes { get; set; }
    public string? PrimaryInfSha256 { get; set; }
}

public sealed class DriverBackupManifest
{
    public string BackupId { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public string ComputerName { get; set; } = "";
    public string WindowsVersion { get; set; } = "";
    public string Architecture { get; set; } = "";
    public string BackupRoot { get; set; } = "";
    public string Notes { get; set; } = "";
    public int ExportedPackageCount { get; set; }
    public int ExcludedInboxCount { get; set; }
    public List<DriverBackupEntry> Entries { get; set; } = new();
}

public sealed record DriverRestoreCandidate(
    DriverBackupEntry Entry,
    string InfFullPath,
    bool IntegrityOk,
    bool CompatibleWithCurrentHardware,
    string MatchedDeviceName,
    string InstalledVersionNow,
    string CompatibilityReason);

public sealed record DriverRestoreInspection(
    DriverBackupManifest Manifest,
    bool ManifestValid,
    string Summary,
    List<DriverRestoreCandidate> Candidates);

public sealed record PostFormatReport(
    DateTime CompletedAt,
    int TotalDevices,
    int DriversUpdated,
    int DriversInstalled,
    int RemainingWithoutUpdate,
    int ProblemDevices,
    bool RebootRequired,
    List<string> AttentionItems,
    List<string> OperationLogs);
