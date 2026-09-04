using System.Text.Json;
using System.Text.Json.Serialization;

namespace StorageHwidChanger.Models;

/// <summary>Snapshot of the original identifiers, so a change can be reverted ("temporary" rewrite).</summary>
public sealed class BackupProfile
{
    public DateTimeOffset CreatedUtc { get; set; } = DateTimeOffset.UtcNow;
    public string MachineName { get; set; } = Environment.MachineName;

    public List<VolumeBackup> Volumes { get; set; } = new();
    public List<DiskBackup> Disks { get; set; } = new();

    public sealed class VolumeBackup
    {
        public required string DriveLetter { get; set; }
        public uint SerialNumber { get; set; }
        public string? FileSystem { get; set; }
    }

    public sealed class DiskBackup
    {
        public required int Index { get; set; }
        public PartitionStyle PartitionStyle { get; set; }
        public uint? MbrSignature { get; set; }
        public Guid? GptDiskId { get; set; }
    }

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter() },
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public void Save(string path)
        => File.WriteAllText(path, JsonSerializer.Serialize(this, Options));

    public static BackupProfile Load(string path)
        => JsonSerializer.Deserialize<BackupProfile>(File.ReadAllText(path), Options)
           ?? throw new InvalidDataException("Backup file is empty or invalid.");

    /// <summary>Default location: %LOCALAPPDATA%\StorageHwidChanger\backup.json</summary>
    public static string DefaultPath
    {
        get
        {
            var dir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "StorageHwidChanger");
            Directory.CreateDirectory(dir);
            return Path.Combine(dir, "backup.json");
        }
    }
}
