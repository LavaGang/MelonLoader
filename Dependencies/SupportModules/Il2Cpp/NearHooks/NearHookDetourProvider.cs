#if ANDROID
using System;
using System.Runtime.InteropServices;
using Il2CppInterop.Runtime.Injection;

namespace MelonLoader.NearHooks;

/// <summary>
/// Dobby-based detour provider that can hook functions down to a single instruction. Functions shorter than a full
/// absolute jump are patched with one "b" to a trampoline slot within branch range, and the slot jumps to the
/// replacement. Based on <see href="https://github.com/All-Of-Us-Mods/FusionCore/blob/among-us/unityLibrary/src/main/jni/fusion/src/hooking/safehook.cpp">FusionCore's safehook by XtraCube</see>.
/// </summary>
public sealed class NearHookDetourProvider(DobbyBackend dobby, TrampolinePool? pool) : INativeDetourProvider
{
    // Dobby's near-branch mode is a global toggle
    private static readonly object s_DobbyLock = new();

    public int MinimumPatchSize => pool != null ? 4 : Arm64.AbsoluteJumpSize;

    public IDisposable Create(nint original, nint target, int functionSize, out nint trampoline)
    {
        if (functionSize == 0 || functionSize >= Arm64.AbsoluteJumpSize)
        {
            lock (s_DobbyLock)
                trampoline = dobby.Hook(original, target);
            return new Detour(dobby, original, null, 0, null);
        }

        if (functionSize < MinimumPatchSize || pool == null)
            throw new InvalidOperationException($"The function at 0x{original:X} is {functionSize} bytes, too small to hook");

        if (!pool.TryAllocate((ulong)original, out var slot))
            throw new InvalidOperationException($"No trampoline slot within branch range of 0x{original:X}");

        try
        {
            Span<byte> jump = stackalloc byte[Arm64.AbsoluteJumpSize];
            Arm64.WriteAbsoluteJump(jump, (ulong)target);
            dobby.CodePatch((nint)slot, jump);

            lock (s_DobbyLock)
            {
                dobby.SetNearBranch(true);
                try
                {
                    trampoline = dobby.Hook(original, (nint)slot);
                }
                finally
                {
                    dobby.SetNearBranch(false);
                }
            }
        }
        catch
        {
            pool.Release(slot);
            throw;
        }

        return new Detour(dobby, original, pool, slot, null);
    }

    public IDisposable Create<TDelegate>(nint original, TDelegate target, out TDelegate trampoline) where TDelegate : Delegate
    {
        var size = NativeFunctionInfo.TryGetFunction(original, out var start, out var functionSize) && start == original ? functionSize : 0;
        var detour = (Detour)Create(original, Marshal.GetFunctionPointerForDelegate(target), size, out var trampolinePointer);
        trampoline = Marshal.GetDelegateForFunctionPointer<TDelegate>(trampolinePointer);
        detour.KeepAlive = target;
        return detour;
    }

    private sealed class Detour(DobbyBackend dobby, nint original, TrampolinePool? pool, ulong slot, Delegate? keepAlive) : IDisposable
    {
        private bool _disposed;

        public Delegate? KeepAlive { get; set; } = keepAlive;

        public void Dispose()
        {
            if (_disposed)
                return;
            _disposed = true;

            lock (s_DobbyLock)
                dobby.Destroy(original);
            if (pool != null && slot != 0)
                pool.Release(slot);
            KeepAlive = null;
        }
    }
}
#endif