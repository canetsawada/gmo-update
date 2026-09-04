namespace StorageHwidChanger.Models;

/// <summary>Recognised on-disk filesystem layouts that carry a volume serial number.</summary>
public enum FileSystemKind
{
    Unknown = 0,
    Fat12,
    Fat16,
    Fat32,
    Ntfs,
    ExFat
}

public enum PartitionStyle
{
    Unknown = 0,
    Mbr,
    Gpt,
    Raw
}

/// <summary>A mounted volume and its OS-level (software) serial number.</summary>
public sealed class VolumeInfo
{
    public required string DriveLetter { get; init; }      // e.g. "C:"
    public string? Label { get; set; }
    public string? FileSystem { get; set; }                // reported by the OS, e.g. "NTFS"
    public uint SerialNumber { get; set; }                 // 32-bit volume serial (XXXX-XXXX)
    public long TotalSizeBytes { get; set; }
    public bool IsRemovable { get; set; }
    public bool IsReady { get; set; }

    /// <summary>Path usable with CreateFile for raw access, e.g. "\\.\C:".</summary>
    public string DevicePath => $@"\\.\{DriveLetter}";

    public string SerialText => $"{(SerialNumber >> 16) & 0xFFFF:X4}-{SerialNumber & 0xFFFF:X4}";

    public override string ToString() => $"{DriveLetter}  {SerialText}  {FileSystem}  {Label}";
}

/// <summary>A physical drive and its disk-level identifiers.</summary>
public sealed class PhysicalDiskInfo
{
    public required int Index { get; init; }               // physical disk number
    public string? Model { get; set; }
    public string? FirmwareSerial { get; set; }            // read-only (firmware burned)
    public string? InterfaceType { get; set; }
    public long SizeBytes { get; set; }
    public PartitionStyle PartitionStyle { get; set; }

    public uint? MbrSignature { get; set; }                // MBR disk signature
    public Guid? GptDiskId { get; set; }                   // GPT disk GUID

    public string DevicePath => $@"\\.\PhysicalDrive{Index}";

    public string IdText => PartitionStyle switch
    {
        PartitionStyle.Mbr => MbrSignature.HasValue ? $"{MbrSignature.Value:X8}" : "(unknown)",
        PartitionStyle.Gpt => GptDiskId.HasValue ? GptDiskId.Value.ToString() : "(unknown)",
        _ => "(n/a)"
    };

    public override string ToString() => $"Disk {Index}  [{PartitionStyle}]  {IdText}  {Model}";
}
