using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace StorageHwidChanger.Native;

/// <summary>Thin RAII wrapper around a raw volume / physical-drive handle.</summary>
internal sealed class RawDevice : IDisposable
{
    public SafeFileHandle Handle { get; }
    public uint BytesPerSector { get; }

    private RawDevice(SafeFileHandle handle, uint bytesPerSector)
    {
        Handle = handle;
        BytesPerSector = bytesPerSector;
    }

    /// <summary>Open a device (e.g. "\\.\C:" or "\\.\PhysicalDrive0") for read/write, exclusive.</summary>
    public static RawDevice Open(string devicePath, bool write)
    {
        uint access = NativeMethods.GENERIC_READ | (write ? NativeMethods.GENERIC_WRITE : 0u);
        // Exclusive access (share=0) is required to lock/write boot sectors.
        uint share = write ? 0u : NativeMethods.FILE_SHARE_READ | NativeMethods.FILE_SHARE_WRITE;
        var handle = NativeMethods.CreateFileW(
            devicePath,
            access,
            share,
            IntPtr.Zero,
            NativeMethods.OPEN_EXISTING,
            NativeMethods.FILE_FLAG_WRITE_THROUGH,
            IntPtr.Zero);

        if (handle.IsInvalid)
        {
            int err = Marshal.GetLastPInvokeError();
            throw new IOException(
                $"Failed to open '{devicePath}' (Win32 error {err}). " +
                "Run as Administrator; the volume may be in use.",
                err);
        }

        uint bps = QueryBytesPerSector(handle);
        return new RawDevice(handle, bps);
    }

    private static uint QueryBytesPerSector(SafeFileHandle handle)
    {
        int size = Marshal.SizeOf<NativeMethods.DISK_GEOMETRY>();
        IntPtr buf = Marshal.AllocHGlobal(size);
        try
        {
            if (NativeMethods.DeviceIoControl(handle, NativeMethods.IOCTL_DISK_GET_DRIVE_GEOMETRY,
                    IntPtr.Zero, 0, buf, (uint)size, out _, IntPtr.Zero))
            {
                var geo = Marshal.PtrToStructure<NativeMethods.DISK_GEOMETRY>(buf);
                if (geo.BytesPerSector is >= 512 and <= 65536)
                    return geo.BytesPerSector;
            }
        }
        finally
        {
            Marshal.FreeHGlobal(buf);
        }
        return 512; // sane default
    }

    public bool TryLockVolume()
        => NativeMethods.DeviceIoControl(Handle, NativeMethods.FSCTL_LOCK_VOLUME,
            IntPtr.Zero, 0, IntPtr.Zero, 0, out _, IntPtr.Zero);

    public bool TryDismountVolume()
        => NativeMethods.DeviceIoControl(Handle, NativeMethods.FSCTL_DISMOUNT_VOLUME,
            IntPtr.Zero, 0, IntPtr.Zero, 0, out _, IntPtr.Zero);

    public void UnlockVolume()
        => NativeMethods.DeviceIoControl(Handle, NativeMethods.FSCTL_UNLOCK_VOLUME,
            IntPtr.Zero, 0, IntPtr.Zero, 0, out _, IntPtr.Zero);

    public byte[] ReadSectors(long offsetSectors, int sectorCount)
    {
        var buffer = new byte[sectorCount * (int)BytesPerSector];
        RandomAccess.Read(Handle, buffer, offsetSectors * BytesPerSector);
        return buffer;
    }

    public void WriteSectors(long offsetSectors, byte[] data)
    {
        if (data.Length % BytesPerSector != 0)
            throw new ArgumentException("Write length must be a multiple of the sector size.");
        RandomAccess.Write(Handle, data, offsetSectors * BytesPerSector);
        RandomAccess.FlushToDisk(Handle);
    }

    public void Dispose() => Handle.Dispose();
}
