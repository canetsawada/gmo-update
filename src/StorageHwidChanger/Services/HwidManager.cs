using StorageHwidChanger.Models;

namespace StorageHwidChanger.Services;

/// <summary>
/// High-level orchestration: snapshot the current identifiers (backup), apply new random ones,
/// and restore the originals. This gives the "temporary" behaviour — every change is reversible
/// from the saved backup.
/// </summary>
public sealed class HwidManager
{
    private readonly InventoryService _inventory = new();
    private readonly VolumeService _volumes = new();
    private readonly DiskService _disks = new();

    public IReadOnlyList<VolumeInfo> Volumes { get; private set; } = Array.Empty<VolumeInfo>();
    public IReadOnlyList<PhysicalDiskInfo> Disks { get; private set; } = Array.Empty<PhysicalDiskInfo>();

    public void Refresh()
    {
        Volumes = _inventory.GetVolumes();
        Disks = _inventory.GetPhysicalDisks();
    }

    /// <summary>Snapshot the current identifiers for the selected volumes / disks.</summary>
    public BackupProfile CreateBackup(
        IEnumerable<VolumeInfo> volumes, IEnumerable<PhysicalDiskInfo> disks)
    {
        var profile = new BackupProfile();
        foreach (var v in volumes)
            profile.Volumes.Add(new BackupProfile.VolumeBackup
            {
                DriveLetter = v.DriveLetter,
                SerialNumber = v.SerialNumber,
                FileSystem = v.FileSystem
            });

        foreach (var d in disks)
            profile.Disks.Add(new BackupProfile.DiskBackup
            {
                Index = d.Index,
                PartitionStyle = d.PartitionStyle,
                MbrSignature = d.MbrSignature,
                GptDiskId = d.GptDiskId
            });

        return profile;
    }

    /// <summary>Apply fresh random identifiers to every selected volume and disk.</summary>
    public void RandomizeAll(
        IEnumerable<VolumeInfo> volumes,
        IEnumerable<PhysicalDiskInfo> disks,
        Action<string> log)
    {
        foreach (var v in volumes)
        {
            if (!v.IsReady) { log($"[skip] {v.DriveLetter} not ready."); continue; }
            try
            {
                uint newSerial = RandomId.NextUInt32();
                uint result = _volumes.ChangeSerial(v, newSerial);
                v.SerialNumber = result;
                log($"[ok]   Volume {v.DriveLetter}: serial -> {v.SerialText}");
            }
            catch (Exception ex)
            {
                log($"[fail] Volume {v.DriveLetter}: {ex.Message}");
            }
        }

        foreach (var d in disks)
        {
            try
            {
                switch (d.PartitionStyle)
                {
                    case PartitionStyle.Mbr:
                        uint sig = RandomId.NextUInt32();
                        _disks.SetMbrSignature(d.Index, sig);
                        d.MbrSignature = sig;
                        log($"[ok]   Disk {d.Index}: MBR signature -> {sig:X8}");
                        break;
                    case PartitionStyle.Gpt:
                        Guid guid = RandomId.NextGuid();
                        _disks.SetGptDiskId(d.Index, guid);
                        d.GptDiskId = guid;
                        log($"[ok]   Disk {d.Index}: GPT id -> {guid}");
                        break;
                    default:
                        log($"[skip] Disk {d.Index}: unsupported partition style ({d.PartitionStyle}).");
                        break;
                }
            }
            catch (Exception ex)
            {
                log($"[fail] Disk {d.Index}: {ex.Message}");
            }
        }
    }

    /// <summary>Restore the original identifiers captured in a backup profile.</summary>
    public void Restore(BackupProfile profile, Action<string> log)
    {
        Refresh();

        foreach (var vb in profile.Volumes)
        {
            var vol = Volumes.FirstOrDefault(v =>
                string.Equals(v.DriveLetter, vb.DriveLetter, StringComparison.OrdinalIgnoreCase));
            if (vol is null) { log($"[skip] Volume {vb.DriveLetter} not present."); continue; }
            try
            {
                uint result = _volumes.ChangeSerial(vol, vb.SerialNumber);
                vol.SerialNumber = result;
                log($"[ok]   Volume {vb.DriveLetter}: restored to {vol.SerialText}");
            }
            catch (Exception ex)
            {
                log($"[fail] Volume {vb.DriveLetter}: {ex.Message}");
            }
        }

        foreach (var db in profile.Disks)
        {
            try
            {
                if (db.PartitionStyle == PartitionStyle.Mbr && db.MbrSignature.HasValue)
                {
                    _disks.SetMbrSignature(db.Index, db.MbrSignature.Value);
                    log($"[ok]   Disk {db.Index}: MBR signature restored to {db.MbrSignature.Value:X8}");
                }
                else if (db.PartitionStyle == PartitionStyle.Gpt && db.GptDiskId.HasValue)
                {
                    _disks.SetGptDiskId(db.Index, db.GptDiskId.Value);
                    log($"[ok]   Disk {db.Index}: GPT id restored to {db.GptDiskId.Value}");
                }
                else
                {
                    log($"[skip] Disk {db.Index}: nothing to restore.");
                }
            }
            catch (Exception ex)
            {
                log($"[fail] Disk {db.Index}: {ex.Message}");
            }
        }
    }
}
