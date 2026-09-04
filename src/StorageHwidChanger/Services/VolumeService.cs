using System.Buffers.Binary;
using System.Text;
using StorageHwidChanger.Models;
using StorageHwidChanger.Native;

namespace StorageHwidChanger.Services;

/// <summary>
/// Reads and rewrites the on-disk volume serial number (Volume ID) that Windows reports for a
/// volume. This is the same identifier that Microsoft's own VolumeID utility changes; it lives in
/// the volume boot record and is safe, supported OS metadata.
/// </summary>
public sealed class VolumeService
{
    // Volume-serial offsets inside the volume boot record, per filesystem.
    private const int FatSerialOffset = 0x27;    // FAT12/16 (4 bytes)
    private const int Fat32SerialOffset = 0x43;  // FAT32   (4 bytes)
    private const int NtfsSerialOffset = 0x48;   // NTFS    (8 bytes)
    private const int ExFatSerialOffset = 0x64;  // exFAT   (4 bytes)

    /// <summary>Populate <see cref="VolumeInfo.SerialNumber"/> and friends from the OS.</summary>
    public static bool TryReadVolumeInfo(VolumeInfo vol)
    {
        var label = new StringBuilder(261);
        var fs = new StringBuilder(261);
        bool ok = NativeMethods.GetVolumeInformationW(
            vol.DriveLetter + "\\", label, label.Capacity,
            out uint serial, out _, out _, fs, fs.Capacity);
        if (!ok)
            return false;

        vol.SerialNumber = serial;
        vol.Label = label.ToString();
        vol.FileSystem = fs.ToString();
        return true;
    }

    public static FileSystemKind DetectFileSystem(byte[] bootSector)
    {
        // NTFS: OEM id "NTFS    " at offset 3.
        if (Matches(bootSector, 3, "NTFS    "))
            return FileSystemKind.Ntfs;
        // exFAT: "EXFAT   " at offset 3.
        if (Matches(bootSector, 3, "EXFAT   "))
            return FileSystemKind.ExFat;
        // FAT32: "FAT32   " at offset 0x52.
        if (Matches(bootSector, 0x52, "FAT32   "))
            return FileSystemKind.Fat32;
        // FAT12/16: "FAT12   " / "FAT16   " / "FAT     " at offset 0x36.
        if (Matches(bootSector, 0x36, "FAT16   ") || Matches(bootSector, 0x36, "FAT12   ")
            || Matches(bootSector, 0x36, "FAT     "))
            return FileSystemKind.Fat16;
        return FileSystemKind.Unknown;
    }

    private static bool Matches(byte[] buf, int offset, string ascii)
    {
        if (offset + ascii.Length > buf.Length) return false;
        for (int i = 0; i < ascii.Length; i++)
            if (buf[offset + i] != (byte)ascii[i]) return false;
        return true;
    }

    /// <summary>
    /// Rewrite the volume serial of <paramref name="vol"/> to <paramref name="newSerial"/>.
    /// Returns the serial the OS reports after the change (re-queried post-write).
    /// </summary>
    public uint ChangeSerial(VolumeInfo vol, uint newSerial)
    {
        using var dev = RawDevice.Open(vol.DevicePath, write: true);

        bool locked = dev.TryLockVolume();
        try
        {
            byte[] boot = dev.ReadSectors(0, 1);
            var fs = DetectFileSystem(boot);

            switch (fs)
            {
                case FileSystemKind.Fat16:
                case FileSystemKind.Fat12:
                    BinaryPrimitives.WriteUInt32LittleEndian(boot.AsSpan(FatSerialOffset, 4), newSerial);
                    dev.WriteSectors(0, boot);
                    break;

                case FileSystemKind.Fat32:
                    BinaryPrimitives.WriteUInt32LittleEndian(boot.AsSpan(Fat32SerialOffset, 4), newSerial);
                    dev.WriteSectors(0, boot);
                    break;

                case FileSystemKind.Ntfs:
                    // NTFS keeps an 8-byte serial; place the requested 32-bit value in the low
                    // dword and a fresh random high dword so the full 64-bit id is unique.
                    BinaryPrimitives.WriteUInt32LittleEndian(boot.AsSpan(NtfsSerialOffset, 4), newSerial);
                    BinaryPrimitives.WriteUInt32LittleEndian(boot.AsSpan(NtfsSerialOffset + 4, 4),
                        RandomId.NextUInt32());
                    dev.WriteSectors(0, boot);
                    break;

                case FileSystemKind.ExFat:
                    WriteExFatSerial(dev, newSerial);
                    break;

                default:
                    throw new NotSupportedException(
                        $"Volume {vol.DriveLetter} uses an unrecognised filesystem; serial not changed.");
            }

            // Force a remount so the new serial is picked up, then re-read what the OS reports.
            dev.TryDismountVolume();
        }
        finally
        {
            if (locked) dev.UnlockVolume();
        }

        // Re-query (best effort) so the caller/UI shows the real resulting serial.
        var probe = new VolumeInfo { DriveLetter = vol.DriveLetter };
        return TryReadVolumeInfo(probe) ? probe.SerialNumber : newSerial;
    }

    /// <summary>
    /// exFAT stores the serial at offset 0x64 in the boot sector and protects the whole main /
    /// backup boot region with a checksum sector that must be recomputed after any change.
    /// </summary>
    private static void WriteExFatSerial(RawDevice dev, uint newSerial)
    {
        int sector = (int)dev.BytesPerSector;

        // Sectors 0..11 = main boot region, 12..23 = backup boot region.
        foreach (long regionStart in new long[] { 0, 12 })
        {
            byte[] region = dev.ReadSectors(regionStart, 12); // 12 sectors
            BinaryPrimitives.WriteUInt32LittleEndian(region.AsSpan(ExFatSerialOffset, 4), newSerial);

            uint checksum = ExFatBootChecksum(region, 11 * sector);
            // Checksum sector (index 11) is filled with the checksum repeated as UInt32.
            int checksumSectorOffset = 11 * sector;
            for (int i = 0; i < sector; i += 4)
                BinaryPrimitives.WriteUInt32LittleEndian(region.AsSpan(checksumSectorOffset + i, 4), checksum);

            dev.WriteSectors(regionStart, region);
        }
    }

    /// <summary>exFAT VBR checksum (bytes 106,107,112 excluded), per the Microsoft exFAT spec.</summary>
    private static uint ExFatBootChecksum(byte[] data, int byteCount)
    {
        uint checksum = 0;
        for (int i = 0; i < byteCount; i++)
        {
            if (i is 106 or 107 or 112)
                continue;
            checksum = ((checksum & 1) != 0 ? 0x80000000u : 0u) + (checksum >> 1) + data[i];
        }
        return checksum;
    }
}
