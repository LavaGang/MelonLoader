#if ANDROID
using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Linq;

namespace MelonLoader.NearHooks;

/// <summary>16-byte trampoline slots within branch range (±128 MiB) of the functions being hooked.</summary>
public sealed class TrampolinePool
{
    public const int SlotSize = Arm64.AbsoluteJumpSize;

    private readonly List<Region> _regions = new();
    private readonly Func<ulong, Region?>? _mapNear;
    private readonly object _lock = new();

    internal sealed class Region(string kind, ulong start, ulong end)
    {
        public string Kind { get; } = kind;
        public ulong Start { get; } = start;
        public ulong End { get; } = end;
        public ulong Next = start;
        public readonly Stack<ulong> Free = new();
    }

    /// <param name="mapNear">Maps fresh memory within branch range of an address, or returns null.</param>
    internal TrampolinePool(IEnumerable<Region> regions, Func<ulong, Region?>? mapNear)
    {
        _regions.AddRange(regions.Where(r => r.End > r.Start));
        _mapNear = mapNear;
    }

    internal IReadOnlyList<Region> Regions => _regions;

    /// <summary>
    /// Creates a pool for the loaded ELF image whose header is at <paramref name="imageBase"/>: the installer-reserved
    /// pool if present, the unused tail of the last executable page, then memory mapped near the target on demand.
    /// </summary>
    public static unsafe TrampolinePool ForImage(nint imageBase, bool allowMappedMemory = true)
    {
        // The program headers follow the ELF header in the first mapped page
        var first64 = new ReadOnlySpan<byte>((void*)imageBase, 64);
        var tableEnd = BinaryPrimitives.ReadUInt64LittleEndian(first64[0x20..]) +
                       (ulong)(BinaryPrimitives.ReadUInt16LittleEndian(first64[0x36..]) * BinaryPrimitives.ReadUInt16LittleEndian(first64[0x38..]));
        if (tableEnd > (ulong)Environment.SystemPageSize)
            throw new BadImageFormatException("Program headers aren't in the first page");

        var headers = new ReadOnlySpan<byte>((void*)imageBase, (int)Math.Max(tableEnd, 64));
        if (!TrampolinePoolMarker.TryReadHeader(headers, out var h, out var error))
            throw new BadImageFormatException(error);

        var segments = new List<TrampolinePoolMarker.Segment>();
        for (var i = 0; i < h.PhNum; i++)
            segments.Add(TrampolinePoolMarker.ReadSegment(headers.Slice((int)(h.PhOff + (ulong)(i * h.PhEntSize)))));

        var loads = segments.Where(s => s.Type == 1).OrderBy(s => s.Vaddr).ToList();
        if (loads.Count == 0)
            throw new BadImageFormatException("No PT_LOAD segment");

        // The header is mapped at the page-aligned address of the first segment
        var first = loads[0];
        var bias = (ulong)imageBase - (first.Align > 1 ? first.Vaddr & ~(first.Align - 1) : first.Vaddr);
        var regions = new List<Region>();

        if (TrampolinePoolMarker.TryGetPool(loads.OrderBy(s => s.Vaddr + s.MemSize).Last(), out var poolStart, out var poolSize))
            regions.Add(new Region("reserved", bias + poolStart, bias + poolStart + (ulong)poolSize));

        // Tail of the last executable page, if no other segment shares that page
        var pageSize = (ulong)Environment.SystemPageSize;
        var text = loads.Where(s => (s.Flags & 1) != 0).OrderBy(s => s.Vaddr + s.MemSize).LastOrDefault();
        if (text.MemSize != 0)
        {
            var end = text.Vaddr + text.MemSize;
            var slackStart = AlignUp(end, SlotSize);
            var slackEnd = AlignUp(end, pageSize);
            var shared = loads.Any(s => s.Vaddr != text.Vaddr && (s.Vaddr & ~(pageSize - 1)) < slackEnd && s.Vaddr + s.MemSize > text.Vaddr);
            if (!shared && slackEnd > slackStart)
                regions.Add(new Region("slack", bias + slackStart, bias + slackEnd));
        }

        return new TrampolinePool(regions, allowMappedMemory ? NearMemory.MapNear : null);
    }

    /// <summary><see cref="ForImage"/> for the image containing <paramref name="address"/>, e.g. any il2cpp_* export.</summary>
    public static TrampolinePool ForImageContaining(nint address, bool allowMappedMemory = true) =>
        ForImage(NearMemory.ImageBase(address), allowMappedMemory);

    /// <summary>Takes a slot within branch range of <paramref name="branchSource"/>.</summary>
    public bool TryAllocate(ulong branchSource, out ulong slot)
    {
        lock (_lock)
        {
            foreach (var region in _regions)
            {
                if (TryTake(region, branchSource, out slot))
                    return true;
            }

            if (_mapNear?.Invoke(branchSource) is { } mapped)
            {
                _regions.Add(mapped);
                if (TryTake(mapped, branchSource, out slot))
                    return true;
            }

            slot = 0;
            return false;
        }
    }

    public void Release(ulong slot)
    {
        lock (_lock)
        {
            var region = _regions.FirstOrDefault(r => slot >= r.Start && slot < r.End);
            region?.Free.Push(slot);
        }
    }

    private static bool TryTake(Region region, ulong branchSource, out ulong slot)
    {
        if (region.Free.Count > 0 && Arm64.IsInBranchRange(branchSource, region.Free.Peek()))
        {
            slot = region.Free.Pop();
            return true;
        }

        // The whole slot has to be reachable, so check both ends
        slot = region.Next;
        if (slot + SlotSize <= region.End && Arm64.IsInBranchRange(branchSource, slot) &&
            Arm64.IsInBranchRange(branchSource, slot + SlotSize - 4))
        {
            region.Next += SlotSize;
            return true;
        }

        slot = 0;
        return false;
    }

    private static ulong AlignUp(ulong value, ulong alignment) => (value + alignment - 1) & ~(alignment - 1);
}
#endif