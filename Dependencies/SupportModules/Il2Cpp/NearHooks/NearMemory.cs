#if ANDROID
using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.IO;
using System.Linq;
using System.Collections.Generic;

namespace MelonLoader.NearHooks;

internal static partial class NearMemory
{
    private const int PROT_READ = 1;
    private const int PROT_WRITE = 2;
    private const int MAP_PRIVATE = 0x02;
    private const int MAP_ANONYMOUS = 0x20;
    private const int MAP_FIXED_NOREPLACE = 0x100000;
    private static readonly nint MapFailed = -1;

    [LibraryImport("libc", SetLastError = true)]
    private static partial nint mmap(nint address, nuint length, int protection, int flags, int fd, nint offset);

    [LibraryImport("libc", SetLastError = true)]
    private static partial int munmap(nint address, nuint length);

    [StructLayout(LayoutKind.Sequential)]
    private struct DlInfo
    {
        public nint FileName, Base, SymbolName, SymbolAddress;
    }

    // dladdr is in libdl on Android and older glibc, libc on newer glibc
    public static unsafe nint ImageBase(nint address)
    {
        foreach (var library in (ReadOnlySpan<string>)["libdl.so", "libdl.so.2", "libc.so.6"])
        {
            if (!System.Runtime.InteropServices.NativeLibrary.TryLoad(library, out var handle) || !System.Runtime.InteropServices.NativeLibrary.TryGetExport(handle, "dladdr", out var dladdr))
                continue;
            DlInfo info;
            if (((delegate* unmanaged<nint, DlInfo*, int>)dladdr)(address, &info) != 0 && info.Base != 0)
                return info.Base;
        }

        throw new InvalidOperationException($"Couldn't find the image containing 0x{address:X}");
    }

    /// <summary>Maps one page in a free gap within branch range of <paramref name="branchSource"/>.</summary>
    public static TrampolinePool.Region? MapNear(ulong branchSource)
    {
        if (!File.Exists("/proc/self/maps"))
            return null;

        var pageSize = (ulong)Environment.SystemPageSize;
        foreach (var candidate in Candidates(ReadMappings(), branchSource, pageSize))
        {
            var result = mmap((nint)candidate, (nuint)pageSize, PROT_READ | PROT_WRITE, MAP_PRIVATE | MAP_ANONYMOUS | MAP_FIXED_NOREPLACE, -1, 0);
            if (result == MapFailed)
                continue;

            // Kernels before 4.17 treat the flag as a plain hint
            if ((ulong)result != candidate)
            {
                munmap(result, (nuint)pageSize);
                continue;
            }

            return new TrampolinePool.Region("mapped", candidate, candidate + pageSize);
        }

        return null;
    }

    // Page-aligned addresses in unmapped gaps, closest to the branch source first
    internal static IEnumerable<ulong> Candidates(List<(ulong Start, ulong End)> mappings, ulong branchSource, ulong pageSize)
    {
        var low = branchSource > (ulong)Arm64.BranchReach ? branchSource - (ulong)Arm64.BranchReach + pageSize : pageSize;
        var high = branchSource + (ulong)Arm64.BranchReach - 2 * pageSize;
        var gaps = new List<(ulong Start, ulong End)>();
        ulong previousEnd = 0;
        foreach (var (start, end) in mappings.OrderBy(m => m.Start))
        {
            if (start > previousEnd)
                gaps.Add((previousEnd, start));
            previousEnd = Math.Max(previousEnd, end);
        }

        gaps.Add((previousEnd, ulong.MaxValue));

        var candidates = new List<ulong>();
        foreach (var (start, end) in gaps)
        {
            var from = Math.Max(AlignUp(start, pageSize), low & ~(pageSize - 1));
            var to = Math.Min(end, high);
            if (to < from + pageSize)
                continue;
            // The end of a gap below the source, or the start of a gap above it, is the nearest point
            candidates.Add(from > branchSource ? from : ((to - pageSize) & ~(pageSize - 1)));
        }

        return candidates.OrderBy(c => c > branchSource ? c - branchSource : branchSource - c);
    }

    private static List<(ulong Start, ulong End)> ReadMappings()
    {
        var mappings = new List<(ulong, ulong)>();
        foreach (var line in File.ReadLines("/proc/self/maps"))
        {
            var dash = line.IndexOf('-');
            var space = line.IndexOf(' ');
            if (dash <= 0 || space <= dash)
                continue;
            if (ulong.TryParse(line.AsSpan(0, dash), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var start) &&
                ulong.TryParse(line.AsSpan(dash + 1, space - dash - 1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var end))
                mappings.Add((start, end));
        }

        return mappings;
    }

    private static ulong AlignUp(ulong value, ulong alignment) => (value + alignment - 1) & ~(alignment - 1);
}
#endif