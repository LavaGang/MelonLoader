#if ANDROID
using System;
using System.Runtime.InteropServices;

namespace MelonLoader.NearHooks;

/// <summary>
/// The Dobby entry points the provider needs. In MelonLoader they come from the Bootstrap's exports (see
/// Bootstrap/DobbyNearExports.cs); outside of it, from a libdobby shared library.
/// </summary>
public sealed unsafe class DobbyBackend
{
    private readonly delegate* unmanaged<nint, nint, nint*, int> _hook;
    private readonly delegate* unmanaged<nint, int> _destroy;
    private readonly delegate* unmanaged<nint, byte*, uint, int> _codePatch;
    private readonly delegate* unmanaged<void> _enableNearBranch;
    private readonly delegate* unmanaged<void> _disableNearBranch;

    public DobbyBackend(nint hook, nint destroy, nint codePatch, nint enableNearBranch, nint disableNearBranch)
    {
        _hook = (delegate* unmanaged<nint, nint, nint*, int>)hook;
        _destroy = (delegate* unmanaged<nint, int>)destroy;
        _codePatch = (delegate* unmanaged<nint, byte*, uint, int>)codePatch;
        _enableNearBranch = (delegate* unmanaged<void>)enableNearBranch;
        _disableNearBranch = (delegate* unmanaged<void>)disableNearBranch;
    }

    /// <summary>Binds to the exports added to MelonLoader's Bootstrap (Bootstrap/DobbyNearExports.cs).</summary>
    public static DobbyBackend FromBootstrap(nint bootstrapHandle) => new(
        NativeLibrary.GetExport(bootstrapHandle, "NearHookAttach"),
        NativeLibrary.GetExport(bootstrapHandle, "NearHookDetach"),
        NativeLibrary.GetExport(bootstrapHandle, "NearHookCodePatch"),
        NativeLibrary.GetExport(bootstrapHandle, "NearHookEnableNearBranch"),
        NativeLibrary.GetExport(bootstrapHandle, "NearHookDisableNearBranch"));

    /// <summary>Binds to a Dobby shared library (older builds export CodePatch, newer ones DobbyCodePatch).</summary>
    public static DobbyBackend FromLibrary(nint handle)
    {
        var codePatch = System.Runtime.InteropServices.NativeLibrary.TryGetExport(handle, "DobbyCodePatch", out var p) ? p : NativeLibrary.GetExport(handle, "CodePatch");
        return new DobbyBackend(
            NativeLibrary.GetExport(handle, "DobbyHook"),
            NativeLibrary.GetExport(handle, "DobbyDestroy"),
            codePatch,
            NativeLibrary.GetExport(handle, "dobby_enable_near_branch_trampoline"),
            NativeLibrary.GetExport(handle, "dobby_disable_near_branch_trampoline"));
    }

    public nint Hook(nint target, nint replacement)
    {
        nint original = 0;
        if (_hook(target, replacement, &original) != 0 || original == 0)
            throw new InvalidOperationException($"Dobby couldn't hook 0x{target:X}");
        return original;
    }

    public void Destroy(nint target)
    {
        var result = _destroy(target);
        if (result is not 0 and not -1)
            throw new InvalidOperationException($"Dobby couldn't remove the hook at 0x{target:X}");
    }

    // Makes the page writable, copies, restores RX and flushes the instruction cache. Must not cross a page.
    public void CodePatch(nint address, ReadOnlySpan<byte> bytes)
    {
        fixed (byte* p = bytes)
        {
            if (_codePatch(address, p, (uint)bytes.Length) != 0)
                throw new InvalidOperationException($"Dobby couldn't write code at 0x{address:X}");
        }
    }

    public void SetNearBranch(bool enabled)
    {
        if (enabled)
            _enableNearBranch();
        else
            _disableNearBranch();
    }
}
#endif