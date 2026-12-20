#if ANDROID
using System.Runtime.InteropServices;

namespace MelonLoader.Bootstrap.RuntimeHandlers.Dotnet;

// Android doesn't use HostFXR so we need to implement our own initialization process
internal static class AndroidCoreClr
{
    // coreclrhost.h
    private delegate int coreclr_initialize_Fn(string exePath, string appDomainName, int count, string[] keys, string[] values, out nint host, out uint domainId);
    private delegate int coreclr_create_delegate_Fn(nint host, uint domainId, string assemblyName, string typeName, string methodName, out nint fnPtr);
    private delegate void coreclr_set_error_writer_Fn(nint errorWriter);

    [UnmanagedCallersOnly]
    private static unsafe void ErrorWriter(byte* message)
        => Exports.AndroidLog($"CoreCLR: {Marshal.PtrToStringUTF8((nint)message)}");

    public static unsafe DotnetHandler.InitializeFn? Start(string dotnetDir, string managedDir)
    {
        if (!NativeLibrary.TryLoad(Path.Combine(dotnetDir, "native", "libcoreclr.so"), out nint coreClrLib))
        {
            Exports.AndroidLog($"Failed to load CoreCLR from: {dotnetDir}");
            return null;
        }

        if (!NativeLibrary.TryGetExport(coreClrLib, "coreclr_initialize", out IntPtr coreClrInitializePtr))
        {
            Exports.AndroidLog($"Failed to get \"coreclr_initialize\" from CoreCLR library: {dotnetDir}");
            return null;
        }
        if (!NativeLibrary.TryGetExport(coreClrLib, "coreclr_create_delegate", out IntPtr coreClrCreateDelegatePtr))
        {
            Exports.AndroidLog($"Failed to get \"coreclr_create_delegate\" from CoreCLR library: {dotnetDir}");
            return null;
        }
        if (!NativeLibrary.TryGetExport(coreClrLib, "coreclr_set_error_writer", out IntPtr coreClrSetErrorWriterPtr))
        {
            Exports.AndroidLog($"Failed to get \"coreclr_set_error_writer\" from CoreCLR library: {dotnetDir}");
            return null;
        }

        var coreClrInitialize = Marshal.GetDelegateForFunctionPointer<coreclr_initialize_Fn>(coreClrInitializePtr);
        var coreClrCreateDelegate = Marshal.GetDelegateForFunctionPointer<coreclr_create_delegate_Fn>(coreClrCreateDelegatePtr);
        var coreClrSetErrorWriter = Marshal.GetDelegateForFunctionPointer<coreclr_set_error_writer_Fn>(coreClrSetErrorWriterPtr);

        coreClrSetErrorWriter((nint)(delegate* unmanaged<byte*, void>)&ErrorWriter);

        string tpa = string.Join(":", Directory.GetFiles(Path.Combine(dotnetDir, "lib", "net10.0"), "*.dll"));

        Dictionary<string, string> properties = new()
        {
            { "TRUSTED_PLATFORM_ASSEMBLIES", tpa },
            { "APP_PATHS", managedDir },
            { "NATIVE_DLL_SEARCH_DIRECTORIES", Path.Combine(dotnetDir, "native") + ":" + managedDir },
            { "APP_CONTEXT_BASE_DIRECTORY", managedDir },
            { "RUNTIME_IDENTIFIER", "android-arm64" },
            { "System.Globalization.Invariant", "true" }
        };

        int hr = coreClrInitialize(
            Path.Combine(managedDir, "MelonLoader.NativeHost.dll"),
            "MelonLoader",
            properties.Count, [.. properties.Keys], [.. properties.Values],
            out nint host, out uint domainId);

        if (hr < 0)
        {
            Exports.AndroidLog($"Failed to initialize CoreCLR: 0x{hr:X}");
            return null;
        }

        hr = coreClrCreateDelegate(host, domainId, "MelonLoader.NativeHost", "MelonLoader.NativeHost.NativeEntryPoint", "NativeEntry", out nint fnPtr);

        if (hr < 0 || fnPtr == IntPtr.Zero)
        {
            Exports.AndroidLog($"Failed to create delegate for NativeEntry: 0x{hr:X}");
            return null;
        }

        return Marshal.GetDelegateForFunctionPointer<DotnetHandler.InitializeFn>(fnPtr);
    }
}
#endif