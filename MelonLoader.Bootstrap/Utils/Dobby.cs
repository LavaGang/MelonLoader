using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MelonLoader.Bootstrap.Utils;

public static partial class Dobby
{
    [LibraryImport("*", EntryPoint = "DobbyHook")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int Hook(nint target, nint detour, ref nint original);

    [LibraryImport("*", EntryPoint = "DobbyDestroy")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int Destroy(nint target);

    // On arm64, Unity builds can export il2cpp_* functions as bare 4-byte `b <impl>` thunks laid out
    // back to back. Dobby writes a 16-byte patch (ldr x17, #8; br x17; <8-byte address>), which would
    // overwrite the neighbouring exports. Hook the thunk's destination instead.
    private static nint ResolveBranchThunks(nint address)
    {
        if (RuntimeInformation.ProcessArchitecture != Architecture.Arm64)
            return address;

        var current = address;
        for (var depth = 0; depth < 8; depth++)
        {
            var insn = (uint)Marshal.ReadInt32(current);
            if ((insn & 0xFC000000u) != 0x14000000u) // unconditional `b imm26` (not `bl`)
                break;

            var offset = (int)((insn & 0x03FFFFFFu) << 6) >> 4; // sign-extend imm26, then * 4
            current += offset;
        }

        if (current != address)
            Core.Logger.Msg($"Hook target 0x{address:X} is a branch thunk; hooking 0x{current:X} instead");

        return current;
    }

    // Identical-code-folded methods share one native body (the extra methods are `b` thunks to it).
    // Hooking the same body twice makes the second trampoline re-enter the first detour forever, so
    // the first hook serves every method that resolves to the same body.
    private static readonly Dictionary<nint, nint> Hooked = [];

    public static nint HookAttach(nint target, nint detour)
    {
        target = ResolveBranchThunks(target);
        lock (Hooked)
        {
            if (Hooked.TryGetValue(target, out var existing))
            {
                Core.Logger.Msg($"Target 0x{target:X} is already hooked; reusing the existing hook");
                return existing;
            }
        }
        nint original = 0;
        if (Hook(target, detour, ref original) != 0)
        {
            throw new AccessViolationException($"Could not prepare patch to target {target:X}");
        }
        lock (Hooked) Hooked[target] = original;
        return original;
    }

    public static void HookDetach(nint target)
    {
        target = ResolveBranchThunks(target);
        lock (Hooked) Hooked.Remove(target);
        var result = Destroy(target);
        if (result is not 0 and not -1)
        {
            throw new AccessViolationException($"Could not destroy patch for target {target:X}");
        }
    }
}