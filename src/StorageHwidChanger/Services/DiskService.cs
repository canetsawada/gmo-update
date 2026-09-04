using System.Diagnostics;
using System.Text;
using StorageHwidChanger.Models;

namespace StorageHwidChanger.Services;

/// <summary>
/// Changes disk-level unique identifiers (MBR disk signature / GPT disk GUID) using the built-in,
/// supported DiskPart command <c>uniqueid disk</c>. These identifiers are per-disk unique ids that
/// software can read; unlike a drive's firmware serial, they are OS-writable and reversible.
/// </summary>
public sealed class DiskService
{
    /// <summary>Set the MBR disk signature (8 hex digits) of the given physical disk.</summary>
    public void SetMbrSignature(int diskIndex, uint signature)
    {
        RunDiskPart($"select disk {diskIndex}\r\nuniqueid disk id={signature:X8}\r\n");
    }

    /// <summary>Set the GPT disk GUID of the given physical disk.</summary>
    public void SetGptDiskId(int diskIndex, Guid guid)
    {
        RunDiskPart($"select disk {diskIndex}\r\nuniqueid disk id={guid:B}\r\n");
    }

    /// <summary>Read the current unique id text DiskPart reports for a disk (MBR hex or GPT GUID).</summary>
    public string? ReadUniqueId(int diskIndex)
    {
        string output = RunDiskPart($"select disk {diskIndex}\r\nuniqueid disk\r\n");
        foreach (var line in output.Split('\n'))
        {
            int idx = line.IndexOf("Disk ID:", StringComparison.OrdinalIgnoreCase);
            if (idx >= 0)
                return line[(idx + "Disk ID:".Length)..].Trim();
        }
        return null;
    }

    private static string RunDiskPart(string script)
    {
        string scriptPath = Path.Combine(Path.GetTempPath(),
            $"shc_dp_{Guid.NewGuid():N}.txt");
        File.WriteAllText(scriptPath, script, new UTF8Encoding(false));
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = "diskpart.exe",
                Arguments = $"/s \"{scriptPath}\"",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8
            };

            using var proc = Process.Start(psi)
                ?? throw new InvalidOperationException("Failed to launch diskpart.exe.");
            string stdout = proc.StandardOutput.ReadToEnd();
            string stderr = proc.StandardError.ReadToEnd();
            proc.WaitForExit(60_000);

            if (proc.ExitCode != 0)
                throw new InvalidOperationException(
                    $"diskpart exited with code {proc.ExitCode}.\n{stdout}\n{stderr}");

            // DiskPart reports failures in its stdout rather than the exit code.
            if (stdout.Contains("DiskPart has encountered an error", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"DiskPart reported an error:\n{stdout}");

            return stdout;
        }
        finally
        {
            try { File.Delete(scriptPath); } catch { /* best effort */ }
        }
    }
}
