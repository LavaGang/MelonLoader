#if ANDROID
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MelonLoader.Bootstrap;

// bionic differs from glibc so it gets its own class
internal static unsafe partial class AndroidNative
{
    internal const int Stdout = 1;
    internal const int Stderr = 2;

    internal const int RtldNow = 0x2;
    internal const int RtldGlobal = 0x100;

    internal const int LogDebug = 3;
    internal const int LogInfo = 4;

    [LibraryImport("libdl", EntryPoint = "dlopen", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial nint Dlopen(string fileName, int flags);

    [LibraryImport("libc", EntryPoint = "pipe")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int Pipe(int* fds);

    [LibraryImport("libc", EntryPoint = "dup2")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int Dup2(int oldFd, int newFd);

    [LibraryImport("libc", EntryPoint = "fdopen", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial nint Fdopen(int fd, string mode);

    [LibraryImport("libc", EntryPoint = "fgets")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial byte* Fgets(byte* buffer, int size, nint stream);

    [LibraryImport("liblog", EntryPoint = "__android_log_write", StringMarshalling = StringMarshalling.Utf8)]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int LogWrite(int prio, string tag, string text);

    // statically linked from the android-arm64 runtime pack
    [LibraryImport("libSystem.Security.Cryptography.Native.Android", EntryPoint = "AndroidCryptoNative_InitLibraryOnLoad")]
    [UnmanagedCallConv(CallConvs = [typeof(CallConvCdecl)])]
    public static partial int CryptoInitLibraryOnLoad(IntPtr vm, IntPtr reserved);
}
#endif
