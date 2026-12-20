#if ANDROID
using System;
using System.Buffers.Binary;

namespace MelonLoader.NearHooks;

/// <summary>
/// Reserves a trampoline pool inside libil2cpp.so at install time by growing its last loadable segment, and finds it
/// again at runtime. Only the program header changes: the extra memory is zero-filled by the loader, so the file keeps
/// its size and still works when mapped straight from the APK.
/// </summary>
/// <remarks>
/// The pool start is recorded in that segment's p_paddr, which loaders ignore for shared objects (glibc rejects
/// anything in the e_ident padding). The pool starts on a 64 KiB boundary so it can be reprotected on 4/16/64 KiB page kernels.
/// </remarks>
public static class TrampolinePoolMarker
{
    public const int DefaultPoolSize = 256 * 1024;
    private const ulong PoolAlignment = 0x10000;

    private const uint PT_LOAD = 1;
    private const uint PF_W = 2;

    /// <summary>Pads an ELF64 AArch64 shared object in place. Returns false with a reason if it can't be padded.</summary>
    public static bool TryPad(Span<byte> elf, int poolSize, out string error)
    {
        error = "";
        if (poolSize <= 0 || (ulong)poolSize % PoolAlignment != 0)
        {
            error = $"Pool size must be a positive multiple of 0x{PoolAlignment:X}";
            return false;
        }

        if (!TryReadHeader(elf, out var header, out error))
            return false;

        var last = FindLastLoad(elf, header);
        if (last < 0)
        {
            error = "No PT_LOAD segment";
            return false;
        }

        var ph = elf.Slice((int)(header.PhOff + (ulong)(last * header.PhEntSize)));
        var segment = ReadSegment(ph);
        if (TryGetPool(segment, out _, out _))
        {
            error = "Already padded";
            return false;
        }

        if (segment.Paddr != segment.Vaddr)
        {
            error = "Unexpected p_paddr in the last PT_LOAD segment";
            return false;
        }

        if ((segment.Flags & PF_W) == 0)
        {
            error = "The last PT_LOAD segment isn't writable";
            return false;
        }

        var poolStart = AlignUp(segment.Vaddr + segment.MemSize, PoolAlignment);
        BinaryPrimitives.WriteUInt64LittleEndian(ph[0x18..], poolStart);
        BinaryPrimitives.WriteUInt64LittleEndian(ph[0x28..], poolStart + (ulong)poolSize - segment.Vaddr);
        return true;
    }

    /// <summary>Pool location relative to the ELF virtual addresses: [<paramref name="start"/>, <paramref name="start"/> + size).</summary>
    public static bool TryGetPoolRange(ReadOnlySpan<byte> elf, out ulong start, out int size)
    {
        start = 0;
        size = 0;
        if (!TryReadHeader(elf, out var header, out _))
            return false;

        var last = FindLastLoad(elf, header);
        return last >= 0 && TryGetPool(ReadSegment(elf.Slice((int)(header.PhOff + (ulong)(last * header.PhEntSize)))), out start, out size);
    }

    internal readonly record struct Segment(uint Type, uint Flags, ulong Vaddr, ulong Paddr, ulong FileSize, ulong MemSize, ulong Align);

    internal static Segment ReadSegment(ReadOnlySpan<byte> ph) => new(
        BinaryPrimitives.ReadUInt32LittleEndian(ph), BinaryPrimitives.ReadUInt32LittleEndian(ph[4..]),
        BinaryPrimitives.ReadUInt64LittleEndian(ph[0x10..]), BinaryPrimitives.ReadUInt64LittleEndian(ph[0x18..]),
        BinaryPrimitives.ReadUInt64LittleEndian(ph[0x20..]), BinaryPrimitives.ReadUInt64LittleEndian(ph[0x28..]),
        BinaryPrimitives.ReadUInt64LittleEndian(ph[0x30..]));

    // A padded segment's p_paddr is the 64 KiB aligned pool start, inside the segment
    internal static bool TryGetPool(Segment segment, out ulong start, out int size)
    {
        start = segment.Paddr;
        var end = segment.Vaddr + segment.MemSize;
        size = (int)Math.Min(end - start, int.MaxValue);
        return segment.Type == PT_LOAD && start != segment.Vaddr && start % PoolAlignment == 0 && start > segment.Vaddr && start < end &&
               (end - start) % PoolAlignment == 0;
    }

    internal readonly record struct Header(ulong PhOff, int PhEntSize, int PhNum);

    internal static bool TryReadHeader(ReadOnlySpan<byte> elf, out Header header, out string error)
    {
        header = default;
        error = "";
        if (elf.Length < 64 || elf[0] != 0x7F || elf[1] != 'E' || elf[2] != 'L' || elf[3] != 'F' || elf[4] != 2 || elf[5] != 1)
        {
            error = "Not a little-endian ELF64 file";
            return false;
        }

        if (BinaryPrimitives.ReadUInt16LittleEndian(elf[0x12..]) != 0xB7)
        {
            error = "Not an AArch64 binary";
            return false;
        }

        header = new Header(BinaryPrimitives.ReadUInt64LittleEndian(elf[0x20..]), BinaryPrimitives.ReadUInt16LittleEndian(elf[0x36..]),
            BinaryPrimitives.ReadUInt16LittleEndian(elf[0x38..]));
        if (header.PhEntSize < 56 || header.PhOff + (ulong)(header.PhNum * header.PhEntSize) > (ulong)elf.Length)
        {
            error = "Truncated program headers";
            return false;
        }

        return true;
    }

    private static int FindLastLoad(ReadOnlySpan<byte> elf, Header header)
    {
        var last = -1;
        ulong lastEnd = 0;
        for (var i = 0; i < header.PhNum; i++)
        {
            var ph = elf.Slice((int)(header.PhOff + (ulong)(i * header.PhEntSize)));
            if (BinaryPrimitives.ReadUInt32LittleEndian(ph) != PT_LOAD)
                continue;
            var end = BinaryPrimitives.ReadUInt64LittleEndian(ph[0x10..]) + BinaryPrimitives.ReadUInt64LittleEndian(ph[0x28..]);
            if (end >= lastEnd)
            {
                lastEnd = end;
                last = i;
            }
        }

        return last;
    }

    private static ulong AlignUp(ulong value, ulong alignment) => (value + alignment - 1) & ~(alignment - 1);
}
#endif