using MelonLoader.Bootstrap.Logging;
using MelonLoader.Bootstrap.RuntimeHandlers.Mono;
using MelonLoader.Bootstrap.Utils;
using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using MelonLoader.Logging;
#if ANDROID
using MelonLoader.Bootstrap.Proxy.Android;
using MelonLoader.Java;
using MelonLoader.Utils;
#endif

namespace MelonLoader.Bootstrap;

internal static class Exports
{
    private static readonly string CurrentAssemblyName = Assembly.GetExecutingAssembly().GetName().Name!;
    
    public static nint LibraryHandle { get; private set; }
    public static string DataDir { get; private set; } = null!;
    
    public static string ProcessPath { get; private set; } = null!;
    public static string ProcessFileName { get; private set; } = null!;
    public static string ProcessFileNameWithoutExt { get; private set; } = null!;
    public static string ProcessDirectory { get; private set; } = null!;
    
#if LINUX || OSX
    private static bool _hookPlayerMainEntered;
    
    private const string LdPreloadEnvName =
#if OSX
        "DYLD_INSERT_LIBRARIES";
#else
        "LD_PRELOAD";
#endif
    
    private const string LdPathEnvName =
#if OSX
        "DYLD_LIBRARY_PATH";
#else
        "LD_LIBRARY_PATH";
#endif
#endif
    
    public const string LibExtension =
#if OSX
        "dylib";
#elif WINDOWS
        "dll";
#else
        "so";
#endif

    // It's not guaranteed that the first call is the one we want: it's possible someone was wrapping
    // the execution from another. We need to at least have good confidence that we're dealing with a
    // Unity game. The following heuristics checks the presence of a gameName_Data or Data folder which
    // is at least required for the game to boot. It's not perfect, but it makes it much more likely to not
    // mess up.
    private static bool Initialize(nint moduleHandle)
    {
        LibraryHandle = moduleHandle;
        
        ProcessPath = Environment.ProcessPath!;
        ProcessFileName = Path.GetFileName(ProcessPath);
        ProcessFileNameWithoutExt = Path.GetFileNameWithoutExtension(ProcessPath);
        ProcessDirectory = Path.GetDirectoryName(ProcessPath)!;

#if OSX
        DataDir = Path.Combine(Path.GetDirectoryName(ProcessDirectory)!, "Resources", "Data");
#elif ANDROID
        DataDir = AndroidBootstrap.GetDataDir();
        if (!AndroidBootstrap.EnsurePerms())
            throw new Exception("Permissions not granted! MelonLoader cannot continue without proper permissions.");

        APKAssetManager.Initialize();
        AndroidLog("JNI initialized!");

        AndroidBootstrap.CopyMelonLoaderData(AndroidBootstrap.GetApkModificationDate());
        AndroidLog("MelonLoader data copied to external storage!");

        // System.load registers the library for Java native-method lookup (the trust manager calls back into it) and runs its JNI_OnLoad
        string cryptoLib = Path.Combine(AndroidBootstrap.DotnetDir!, "native", "libSystem.Security.Cryptography.Native.Android.so");
        using JClass systemClass = JNI.FindClass("java/lang/System");
        using JString cryptoPath = JNI.NewString(cryptoLib);
        JNI.CallStaticVoidMethod(systemClass, JNI.GetStaticMethodID(systemClass, "load", "(Ljava/lang/String;)V"), new JValue(cryptoPath));
        JNI.CheckExceptionAndThrow();
#else
        DataDir = Path.Combine(ProcessDirectory, "Data");
        if (!Directory.Exists(DataDir))
            DataDir = Path.Combine(ProcessDirectory, ProcessFileNameWithoutExt + "_Data");
#endif
        return Directory.Exists(DataDir);
    }

#if LINUX || OSX
    // We have confirmed Unity is about to get its main invoked, but we need to protect us against
    // double entry from other processes the game might launch. The most reliable way is to simply cut
    // original link meaning remove ourselves from LD_PRELOAD / LD_LIBRARY_PATH. It's much safer anyway
    // since hooking on libc's "pre main" is inherently dangerous so the less time we have this, the better
    private static void RemoveLibraryPreloadEnv()
    {
        string[] ldPreloads = Environment.GetEnvironmentVariable(LdPreloadEnvName)!.Split(":");
        // Entries may be absolute paths: melonloader-launch.sh injects the bootstrap by its full path
        string newLdPreload = string.Join(':', ldPreloads.Where(x => Path.GetFileName(x) != $"{CurrentAssemblyName}.{LibExtension}"));
        string[]? ldLibraryPaths = Environment.GetEnvironmentVariable(LdPathEnvName)?.Split(":");

        // It's possible to hook without a library path set so we only remove ourselves if the variable had a value
        if (ldLibraryPaths is not null && ldLibraryPaths.Length > 0)
        {
            string expectedLibFullPath =
#if OSX
                Path.GetDirectoryName(Path.GetDirectoryName(Path.GetDirectoryName(ProcessDirectory)))!;
#else
                ProcessDirectory;
#endif

            string newLibraryPath = string.Join(':', ldLibraryPaths
                .Where(x => x.Length != 0 && expectedLibFullPath != Path.TrimEndingDirectorySeparator(Path.GetFullPath(x))));
            LibcNative.Setenv(LdPathEnvName, newLibraryPath, true);
            Environment.SetEnvironmentVariable(LdPathEnvName, newLibraryPath);
        }
        LibcNative.Setenv(LdPreloadEnvName, newLdPreload, true);
        Environment.SetEnvironmentVariable(LdPreloadEnvName, newLdPreload);
    }
#endif

#if WINDOWS
    // https://github.com/Xpl0itR/NativeDllMain
    [UnmanagedCallersOnly(EntryPoint = "DllProcessAttach")]
    [RequiresDynamicCode("Calls InitConfig")]
    public static bool WindowsEntryPoint(nint hModule)
    {
        if (!Initialize(hModule))
            return true;

        Proxy.ProxyResolver.Init(hModule);
        Core.Init();

        return true;
    }
#elif OSX
    [UnmanagedCallersOnly(EntryPoint = "Init", CallConvs = [typeof(CallConvCdecl)])]
    [RequiresDynamicCode("Calls InitConfig")]
    public static void Init()
    {
        // Double entry protection against the same process
        if (_hookPlayerMainEntered)
            return;

        string libraryPath = $"{CurrentAssemblyName}.dylib";
        if (!NativeLibrary.TryLoad(libraryPath, out nint handle)
            || !Initialize(handle))
            return;

        _hookPlayerMainEntered = true;

        RemoveLibraryPreloadEnv();
        Core.Init();
    }
#elif LINUX
    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    private unsafe delegate int MainFn(int argc, char** argv, char** envp);

    private static MainFn? _originalMain;

    // The Linux entrypoint involves exposing our version of __libc_start_main as it's the only
    // symbol we have a guarantee will be called no matter the Unity version. Helpfully for us,
    // the function receives the main function as argument so we can capture it and pass our own
    // main to the real __libc_start_main. This will make libc call us as the main which allows us
    // to hook at the moment PlayerMain would be called, but still allow Unity to proceed with its
    // original PlayerMain. This works because part of LD_PRELOAD feature is exposing the same symbol
    // as another library will make it be used instead of the original.
    [UnmanagedCallersOnly(EntryPoint = "__libc_start_main", CallConvs = [typeof(CallConvCdecl)])]
    [RequiresDynamicCode("Uses a delegate that calls InitConfig")]
    public static unsafe int LibCStartMain(
        delegate* unmanaged[Cdecl]<int, char**, char**, int> main,
        int argc,
        char** argv,
        nint init,
        nint fini,
        nint rtLdFini,
        nint stackEnd)
    {
        // Double entry protection against the same process
        if (_hookPlayerMainEntered)
            return LibcNative.LibCStartMain(main, argc, argv, init, fini, rtLdFini, stackEnd);
        
        string libraryPath = Path.Join(Path.GetDirectoryName(Environment.ProcessPath), $"{CurrentAssemblyName}.so");
        if (!File.Exists(libraryPath)
            || !NativeLibrary.TryLoad(libraryPath, out nint handle)
            || !Initialize(handle))
            return LibcNative.LibCStartMain(main, argc, argv, init, fini, rtLdFini, stackEnd);

        RemoveLibraryPreloadEnv();

        // Finally, we can redirect to our main
        _originalMain ??= Marshal.GetDelegateForFunctionPointer<MainFn>((nint)main);
        return LibcNative.LibCStartMain(&HookPlayerMain, argc, argv, init, fini, rtLdFini, stackEnd);
    }

    // This should only be called following a successful redirection by our __libc_start_main hook, and it
    // should only ever be called once since this getting called implies we removed ourselves from
    // LD_PRELOAD / LD_LIBRARY_PATH
    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    [RequiresDynamicCode("Calls InitConfig")]
    public static unsafe int HookPlayerMain(int argc, char** argv, char** envp)
    {
        if (_originalMain is null)
            return 0;

        if (_hookPlayerMainEntered)
            return _originalMain(argc, argv, envp);

        _hookPlayerMainEntered = true;

        Core.Init();
        return _originalMain(argc, argv, envp);
    }
#elif ANDROID
    public static void AndroidLog(string text) => AndroidNative.LogWrite(AndroidNative.LogInfo, "MelonLoader", text);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    [RequiresDynamicCode("Calls MelonLoader.Bootstrap.Proxy.Android.AndroidBootstrap.LoadBootstrap()")]
    private static unsafe byte AndroidLoad(void* env, void* jobject, void* str)
    {
        AndroidLoadUnity();

        // NativeAOT logs everything to stdout/err, this allows us to see these logs in logcat with our logs
        StdRedirect.RedirectStdOut();
        StdRedirect.RedirectStdErr();

        IntPtr module = NativeLibrary.Load("libmain.so");

        if (!Initialize(module))
            return 0;

        Core.Init();

        return 1;
    }

    private static void AndroidLoadUnity() => AndroidCallJniOnLoad("libunity.so");

    // dlopen skips JNI_OnLoad, which only System.loadLibrary runs. Call it from a Java-entered
    // thread so FindClass uses the app's class loader.
    internal static unsafe bool AndroidCallJniOnLoad(string library)
    {
        if (!NativeLibrary.TryLoad(library, out var handle))
        {
            AndroidLog($"Failed to load {library}");
            return false;
        }

        if (!NativeFunc.GetExport<JNI_OnLoadFunc>(handle, "JNI_OnLoad", out var jniOnLoad))
        {
            AndroidLog($"Can't find JNI_OnLoad in {library}");
            return false;
        }

        jniOnLoad((IntPtr)JNI.VM, IntPtr.Zero);
        return true;
    }

    [UnmanagedFunctionPointer(CallingConvention.Cdecl)]
    public delegate nint JNI_OnLoadFunc(IntPtr vm, IntPtr reserved);

    [UnmanagedCallersOnly(CallConvs = [typeof(CallConvCdecl)])]
    private static unsafe byte AndroidUnload(void* vm, void* reserved)
    {
        AndroidLog("Unload called");
        return 1;
    }

    [UnmanagedCallersOnly(EntryPoint = "JNI_OnLoad")]
    public static unsafe JNI.Version JNI_OnLoad(IntPtr vm, void* reserved)
    {
        JNI.Initialize(vm);

        // the crypto shim linked into this library keeps its own JavaVM; System.Security.Cryptography crashes without it
        AndroidNative.CryptoInitLibraryOnLoad(vm, IntPtr.Zero);
        JClass nativeLoader = JNI.FindClass("com/unity3d/player/NativeLoader");
        if (!nativeLoader.Valid())
        {
            AndroidLog("Cannot find NativeLoader class");
            return JNI.Version.V1_6;
        }

        var methods = (JNINativeMethod*)NativeMemory.Alloc((nuint)(sizeof(JNINativeMethod) * 2));

        methods[0] = new JNINativeMethod { Name = Utf8StringMarshaller.ConvertToUnmanaged("load"), Signature = Utf8StringMarshaller.ConvertToUnmanaged("(Ljava/lang/String;)Z"), FnPtr = (delegate* unmanaged[Cdecl]<void*, void*, void*, byte>)&AndroidLoad };
        methods[1] = new JNINativeMethod { Name = Utf8StringMarshaller.ConvertToUnmanaged("unload"), Signature = Utf8StringMarshaller.ConvertToUnmanaged("()Z"), FnPtr = (delegate* unmanaged[Cdecl]<void*, void*, byte>)&AndroidUnload };

        var registerNatives = JNI.Env->Functions->RegisterNatives(JNI.Env, nativeLoader.Handle, (IntPtr)methods, 2);
        if (registerNatives != 0)
        {
            AndroidLog("Failed to register native methods");
        }
        return JNI.Version.V1_6;
    }

    private unsafe struct JNINativeMethod
    {
        public byte* Name;
        public byte* Signature;
        public void* FnPtr;
    }
#endif

    // Herp: This is dirty Managed->Native->Managed pointer manipulation but trying to return a pointer causes crashes
    [UnmanagedCallersOnly(EntryPoint = "NativeHookAttach")]
    public static unsafe void NativeHookAttach(nint* target, nint detour)
    {
        *target = Dobby.HookAttach(*target, detour);
    }
    [UnmanagedCallersOnly(EntryPoint = "NativeHookDetach")]
    public static unsafe void NativeHookDetach(nint* target, nint detour)
    {
        Dobby.HookDetach(*target);
    }

#if ANDROID
    // Used by NearHooks' DobbyBackend. These return Dobby's status: exceptions can't cross an UnmanagedCallersOnly boundary.
    [UnmanagedCallersOnly(EntryPoint = "NearHookAttach")]
    public static unsafe int NearHookAttach(nint target, nint replacement, nint* original)
    {
        try
        {
            *original = Dobby.HookAttach(target, replacement);
            return 0;
        }
        catch
        {
            return -1;
        }
    }

    [UnmanagedCallersOnly(EntryPoint = "NearHookDetach")]
    public static int NearHookDetach(nint target)
    {
        try
        {
            Dobby.HookDetach(target);
            return 0;
        }
        catch
        {
            return -1;
        }
    }

    [UnmanagedCallersOnly(EntryPoint = "NearHookCodePatch")]
    public static unsafe int NearHookCodePatch(nint address, byte* buffer, uint size)
    {
        try
        {
            Dobby.CodePatch(address, buffer, size);
            return 0;
        }
        catch
        {
            return -1;
        }
    }

    [UnmanagedCallersOnly(EntryPoint = "NearHookEnableNearBranch")]
    public static void NearHookEnableNearBranch() => Dobby.EnableNearBranch();

    [UnmanagedCallersOnly(EntryPoint = "NearHookDisableNearBranch")]
    public static void NearHookDisableNearBranch() => Dobby.DisableNearBranch();
#endif

    [UnmanagedCallersOnly(EntryPoint = "LogMsg")]
    public static unsafe void LogMsg(ColorARGB* msgColor, char* msg, int msgLength, ColorARGB* sectionColor, char* section, int sectionLength, char* strippedMsg, int strippedMsgLength)
    {
        if (msgColor == null || msg == null)
        {
            MelonLogger.LogSpacer();
            return;
        }

        var mMsg = new ReadOnlySpan<char>(msg, msgLength);
        var mStrippedMsg = new ReadOnlySpan<char>(strippedMsg, strippedMsgLength);

        if (sectionColor == null || section == null)
        {
            MelonLogger.Log(*msgColor, mMsg, mStrippedMsg);
            return;
        }

        MelonLogger.Log(*msgColor, mMsg, *sectionColor, new(section, sectionLength), mStrippedMsg);
    }

    [UnmanagedCallersOnly(EntryPoint = "LogError")]
    public static unsafe void LogError(char* msg, int msgLength, char* section, int sectionLength, bool warning)
    {
        var mMsg = new ReadOnlySpan<char>(msg, msgLength);
        if (section == null)
        {
            if (warning)
                MelonLogger.LogWarning(mMsg);
            else
                MelonLogger.LogError(mMsg);

            return;
        }

        if (warning)
            MelonLogger.LogWarning(mMsg, new(section, sectionLength));
        else
            MelonLogger.LogError(mMsg, new(section, sectionLength));
    }

    [UnmanagedCallersOnly(EntryPoint = "LogMelonInfo")]
    public static unsafe void LogMelonInfo(ColorARGB* nameColor, char* name, int nameLength, char* info, int infoLength)
    {
        MelonLogger.LogMelonInfo(*nameColor, new(name, nameLength), new(info, infoLength));
    }

    [UnmanagedCallersOnly(EntryPoint = "MonoInstallHooks")]
    public static void MonoInstallHooks()
    {
        MonoHandler.InstallHooks();
    }

    [UnmanagedCallersOnly(EntryPoint = "MonoGetDomainPtr")]
    public static nint MonoGetDomainPtr()
    {
        return MonoHandler.Domain;
    }

    [UnmanagedCallersOnly(EntryPoint = "MonoGetRuntimeHandle")]
    public static nint MonoGetRuntimeHandle()
    {
        return MonoHandler.Mono.Handle;
    }

    [UnmanagedCallersOnly(EntryPoint = "IsConsoleOpen")]
    [return: MarshalAs(UnmanagedType.U1)]
    public static bool IsConsoleOpen()
    {
        return ConsoleHandler.HasOwnWindow;
    }

    [UnmanagedCallersOnly(EntryPoint = "GetLoaderConfig")]
    public static unsafe void GetLoaderConfig(nint* pConfig)
    {
        Marshal.StructureToPtr(LoaderConfig.Current, *pConfig, false);
    }

    [UnmanagedCallersOnly(EntryPoint = "Il2CppGenerate")]
    [return: MarshalAs(UnmanagedType.U1)]
    public static unsafe bool Il2CppGenerate(char* binaryPath, int binaryPathLength, char* metadataPath, int metadatPathLength, char* dataDirectory, int dataDirectoryLength, char* outputFolder, int outputFolderLength, char* unstripDirectory, int unstripDirectoryLength, char* unityVersion, int unityVersionLength)
    {
        return RuntimeHandlers.Il2Cpp.Il2CppInteropGeneration.Run(new string(binaryPath, 0, binaryPathLength), new string(metadataPath, 0, metadatPathLength), new string(dataDirectory, 0, dataDirectoryLength), new string(outputFolder, 0, outputFolderLength), new string(unstripDirectory, 0, unstripDirectoryLength), new string(unityVersion, 0, unityVersionLength));
    }

#if ANDROID
    [UnmanagedCallersOnly(EntryPoint = "AndroidGetJavaVM")]
    public static unsafe IntPtr AndroidGetJavaVM()
    {
        return (IntPtr)JNI.VM;
    }
#endif
}