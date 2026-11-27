using System.Runtime.InteropServices;
namespace Factory;

internal static class Resources
{
    private const ulong MiB = 1024 * 1024;
    public const ulong MinimumHeadroomMiB = 4096;

    public static ResourceCheck Check()
    {
        if (!OperatingSystem.IsWindows()) return new(false, "windows_sample_unavailable", null, null, null, MinimumHeadroomMiB);
        var size = (uint)Marshal.SizeOf<PerformanceInformation>();
        if (!GetPerformanceInfo(out var snapshot, size) || snapshot.PageSize == 0 || snapshot.CommitLimit < snapshot.CommitTotal)
            return new(false, "windows_sample_unavailable", null, null, null, MinimumHeadroomMiB);
        var physical = (ulong)snapshot.PhysicalAvailable * (ulong)snapshot.PageSize / MiB;
        var commit = (ulong)(snapshot.CommitLimit - snapshot.CommitTotal) * (ulong)snapshot.PageSize / MiB;
        var peak = (ulong)snapshot.CommitPeak * (ulong)snapshot.PageSize / MiB;
        var ready = physical >= MinimumHeadroomMiB && commit >= MinimumHeadroomMiB;
        return new(ready, ready ? "headroom_available" : "memory_deferred", physical, commit, peak, MinimumHeadroomMiB);
    }

    [DllImport("psapi.dll", ExactSpelling = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetPerformanceInfo(out PerformanceInformation information, uint size);

    [StructLayout(LayoutKind.Sequential)]
    private struct PerformanceInformation
    {
        public uint Size;
        public nuint CommitTotal;
        public nuint CommitLimit;
        public nuint CommitPeak;
        public nuint PhysicalTotal;
        public nuint PhysicalAvailable;
        public nuint SystemCache;
        public nuint KernelTotal;
        public nuint KernelPaged;
        public nuint KernelNonpaged;
        public nuint PageSize;
        public uint HandleCount;
        public uint ProcessCount;
        public uint ThreadCount;
    }
}

internal sealed record ResourceCheck(bool Ready, string Code, ulong? AvailablePhysicalMiB, ulong? CommitHeadroomMiB,
    ulong? SystemCommitPeakMiB, ulong MinimumHeadroomMiB);
