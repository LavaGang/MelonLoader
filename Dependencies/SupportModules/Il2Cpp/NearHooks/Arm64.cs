#if ANDROID
using System;
using System.Buffers.Binary;

namespace MelonLoader.NearHooks;

internal static class Arm64
{
    // b imm26: signed word offset from the branch itself
    public const long BranchReach = 128L * 1024 * 1024;

    public const int AbsoluteJumpSize = 16;

    public static bool IsInBranchRange(ulong from, ulong to)
    {
        var offset = (long)(to - from);
        return offset >= -BranchReach && offset < BranchReach;
    }

    // ldr x16, #8; br x16; .quad target
    public static void WriteAbsoluteJump(Span<byte> destination, ulong target)
    {
        BinaryPrimitives.WriteUInt32LittleEndian(destination, 0x58000050);
        BinaryPrimitives.WriteUInt32LittleEndian(destination[4..], 0xD61F0200);
        BinaryPrimitives.WriteUInt64LittleEndian(destination[8..], target);
    }
}
#endif