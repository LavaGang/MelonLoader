using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MelonLoader.Bootstrap.Utils;

public static unsafe partial class Dobby
{
    [LibraryImport("*", EntryPoint = "DobbyHook")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int Hook(nint target, nint detour, ref nint original);

    [LibraryImport("*", EntryPoint = "DobbyDestroy")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int Destroy(nint target);

#if ANDROID
    // Called DobbyCodePatch in newer Dobby builds; the x86 Dobby builds lack the near-branch toggles
    [LibraryImport("*", EntryPoint = "CodePatch")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    private static partial int DobbyCodePatch(nint address, byte* buffer, uint size);

    [LibraryImport("*", EntryPoint = "dobby_enable_near_branch_trampoline")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void EnableNearBranch();

    [LibraryImport("*", EntryPoint = "dobby_disable_near_branch_trampoline")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial void DisableNearBranch();
#endif

    public static nint HookAttach(nint target, nint detour)
    {
        nint original = 0;
        if (Hook(target, detour, ref original) != 0)
        {
            throw new AccessViolationException($"Could not prepare patch to target {target:X}");
        }
        return original;
    }

    public static void HookDetach(nint target)
    {
        var result = Destroy(target);
        if (result is not 0 and not -1)
        {
            throw new AccessViolationException($"Could not destroy patch for target {target:X}");
        }
    }

#if ANDROID
    public static void CodePatch(nint address, byte* buffer, uint size)
    {
        var result = DobbyCodePatch(address, buffer, size);
        if (result != 0)
        {
            throw new AccessViolationException($"Could not patch code at address {address:X}");
        }
    }
#endif
}