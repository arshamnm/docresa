using System.Diagnostics;
using System.Globalization;

namespace Docresa.Infrastructure.Storage;

/// <summary>Starts the importer with Linux resource limits, locally or in an explicitly configured WSL distribution.</summary>
public static class ImportProcess
{
    private static string? Distro => Environment.GetEnvironmentVariable("DOCRESA_WSL_DISTRO");
    private static string? Root => Environment.GetEnvironmentVariable("DOCRESA_WSL_IMPORTER_ROOT");
    private static string? Node => Environment.GetEnvironmentVariable("DOCRESA_WSL_NODE");

    public static bool IsSupported => OperatingSystem.IsLinux() ||
        (OperatingSystem.IsWindows() && !string.IsNullOrWhiteSpace(Distro) &&
         Root?.StartsWith('/') == true && Node?.StartsWith('/') == true);

    public static ProcessStartInfo Create(string script, long memoryBytes, int cpuSeconds, int heapMiB)
    {
        if (!IsSupported) throw new PlatformNotSupportedException("Linux import isolation is unavailable.");
        var wsl = OperatingSystem.IsWindows();
        var start = new ProcessStartInfo
        {
            FileName = wsl ? Path.Combine(Environment.SystemDirectory, "wsl.exe") : "prlimit",
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardOutput = true,
            RedirectStandardError = true, CreateNoWindow = true
        };
        if (wsl)
        {
            start.ArgumentList.Add("--distribution");
            start.ArgumentList.Add(Distro!);
            start.ArgumentList.Add("--exec");
            // Bound wall time even if the Windows launcher is terminated.
            start.ArgumentList.Add("/usr/bin/timeout");
            start.ArgumentList.Add("--kill-after=2s");
            start.ArgumentList.Add((cpuSeconds + 15).ToString(CultureInfo.InvariantCulture) + "s");
            start.ArgumentList.Add("/usr/bin/prlimit");
        }
        start.ArgumentList.Add($"--as={memoryBytes}");
        start.ArgumentList.Add($"--cpu={cpuSeconds}");
        start.ArgumentList.Add("--");
        start.ArgumentList.Add(wsl ? Node! : "node");
        start.ArgumentList.Add($"--max-old-space-size={heapMiB}");
        start.ArgumentList.Add(wsl ? $"{Root!.TrimEnd('/')}/packages/design-importer/src/{Path.GetFileName(script)}" : script);
        return start;
    }

    public static string OutputPath(string path)
    {
        if (!OperatingSystem.IsWindows()) return path;
        var full = Path.GetFullPath(path);
        if (full.Length < 3 || !char.IsAsciiLetter(full[0]) || full[1] != ':' || full[2] != '\\')
            throw new ArgumentException("WSL import output must be on a mounted Windows drive.", nameof(path));
        return $"/mnt/{char.ToLowerInvariant(full[0])}/{full[3..].Replace('\\', '/')}";
    }
}
