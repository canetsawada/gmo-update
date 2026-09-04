using System.Management;
using StorageHwidChanger.Models;

namespace StorageHwidChanger.Services;

/// <summary>Enumerates mounted volumes and physical disks with their current identifiers.</summary>
public sealed class InventoryService
{
    public IReadOnlyList<VolumeInfo> GetVolumes()
    {
        var list = new List<VolumeInfo>();
        foreach (var drive in DriveInfo.GetDrives())
        {
            // Only fixed / removable disk volumes carry a rewritable boot-sector serial.
            if (drive.DriveType is not (DriveType.Fixed or DriveType.Removable))
                continue;

            var vol = new VolumeInfo
            {
                DriveLetter = drive.Name.TrimEnd('\\'), // "C:\" -> "C:"
                IsReady = drive.IsReady,
                IsRemovable = drive.DriveType == DriveType.Removable
            };

            if (drive.IsReady)
            {
                try { vol.TotalSizeBytes = drive.TotalSize; } catch { /* ignore */ }
                VolumeService.TryReadVolumeInfo(vol);
            }

            list.Add(vol);
        }
        return list;
    }

    public IReadOnlyList<PhysicalDiskInfo> GetPhysicalDisks()
    {
        var list = new List<PhysicalDiskInfo>();

        var scope = new ManagementScope(@"\\.\root\Microsoft\Windows\Storage");
        scope.Connect();

        using var searcher = new ManagementObjectSearcher(scope,
            new ObjectQuery("SELECT * FROM MSFT_Disk"));

        foreach (ManagementBaseObject o in searcher.Get())
        {
            using var mo = (ManagementObject)o;

            int number = Convert.ToInt32(mo["Number"]);
            var disk = new PhysicalDiskInfo
            {
                Index = number,
                Model = mo["FriendlyName"] as string,
                FirmwareSerial = (mo["SerialNumber"] as string)?.Trim(),
                SizeBytes = mo["Size"] is not null ? Convert.ToInt64(mo["Size"]) : 0,
                PartitionStyle = (Convert.ToInt32(mo["PartitionStyle"])) switch
                {
                    1 => PartitionStyle.Mbr,
                    2 => PartitionStyle.Gpt,
                    _ => PartitionStyle.Raw
                }
            };

            if (disk.PartitionStyle == PartitionStyle.Mbr && mo["Signature"] is not null)
                disk.MbrSignature = Convert.ToUInt32(mo["Signature"]);

            if (disk.PartitionStyle == PartitionStyle.Gpt && mo["Guid"] is string g
                && Guid.TryParse(g, out var parsed))
                disk.GptDiskId = parsed;

            list.Add(disk);
        }

        list.Sort((a, b) => a.Index.CompareTo(b.Index));
        return list;
    }
}
