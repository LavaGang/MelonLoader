#if WINDOWS && PROXY_FORWARD
using System.Runtime.InteropServices;

namespace MelonLoader.Bootstrap.Proxy;

internal static unsafe partial class ForwardDispatch
{
    private const int S_FALSE = 1;
    private const int E_FAIL = unchecked((int)0x80004005);
    private const int CLASS_E_CLASSNOTAVAILABLE = unchecked((int)0x80040111);

    private static nint _systemModule = -1;

    private static nint SystemModule()
    {
        if (_systemModule != -1)
            return _systemModule;

        _systemModule = 0;
        var buffer = stackalloc char[1024];
        var len = GetModuleFileNameW(Exports.LibraryHandle, buffer, 1024);
        if (len == 0)
            return 0;

        var name = Path.GetFileName(new string(buffer, 0, (int)len));
        var systemPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), name);
        if (NativeLibrary.TryLoad(systemPath, out var handle))
            _systemModule = handle;
        return _systemModule;
    }

    private static nint Resolve(string export)
    {
        var module = SystemModule();
        return module != 0 && NativeLibrary.TryGetExport(module, export, out var address) ? address : 0;
    }

    [UnmanagedCallersOnly(EntryPoint = "DispatchDllCanUnloadNow")]
    public static int DllCanUnloadNow()
    {
        return S_FALSE;
    }

    [UnmanagedCallersOnly(EntryPoint = "DispatchDllGetClassObject")]
    public static int DllGetClassObject(Guid* clsid, Guid* iid, void** ppv)
    {
        var fn = (delegate* unmanaged[Stdcall]<Guid*, Guid*, void**, int>)Resolve("DllGetClassObject");
        if (fn == null)
        {
            if (ppv != null)
                *ppv = null;
            return CLASS_E_CLASSNOTAVAILABLE;
        }
        return fn(clsid, iid, ppv);
    }

    [UnmanagedCallersOnly(EntryPoint = "DispatchDllRegisterServer")]
    public static int DllRegisterServer()
    {
        var fn = (delegate* unmanaged[Stdcall]<int>)Resolve("DllRegisterServer");
        return fn == null ? E_FAIL : fn();
    }

    [UnmanagedCallersOnly(EntryPoint = "DispatchDllUnregisterServer")]
    public static int DllUnregisterServer()
    {
        var fn = (delegate* unmanaged[Stdcall]<int>)Resolve("DllUnregisterServer");
        return fn == null ? E_FAIL : fn();
    }

    [UnmanagedCallersOnly(EntryPoint = "DispatchDebugSetMute")]
    public static void DebugSetMute()
    {
        var fn = (delegate* unmanaged[Stdcall]<void>)Resolve("DebugSetMute");
        if (fn != null)
            fn();
    }

    [LibraryImport("kernel32.dll")]
    private static partial uint GetModuleFileNameW(nint module, char* filename, uint size);
}
#endif
