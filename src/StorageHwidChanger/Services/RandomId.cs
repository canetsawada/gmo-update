using System.Security.Cryptography;

namespace StorageHwidChanger.Services;

/// <summary>Cryptographically strong random identifiers for spoofed serials / GUIDs.</summary>
public static class RandomId
{
    public static uint NextUInt32()
    {
        Span<byte> b = stackalloc byte[4];
        RandomNumberGenerator.Fill(b);
        uint v = BitConverter.ToUInt32(b);
        return v == 0 ? 1u : v; // avoid a zero id
    }

    public static Guid NextGuid() => Guid.NewGuid();
}
