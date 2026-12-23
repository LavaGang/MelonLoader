using MelonLoader.Bootstrap;

namespace MelonLoader.InternalUtils;

internal class BootstrapLibrary
{
    internal NativeHookFn NativeHookAttach { get; private set; }
    internal NativeHookFn NativeHookDetach { get; private set; }
    internal LogMsgFn LogMsg { get; private set; }
    internal LogErrorFn LogError { get; private set; }
    internal LogMelonInfoFn LogMelonInfo { get; private set; }
    internal ActionFn MonoInstallHooks { get; private set; }
    internal PtrRetFn MonoGetDomainPtr { get; private set; }
    internal PtrRetFn MonoGetRuntimeHandle { get; private set; }
    internal BoolRetFn IsConsoleOpen { get; private set; }
    internal GetLoaderConfigFn GetLoaderConfig { get; private set; }
    internal Il2CppGenerateFn Il2CppGenerate { get; private set; }
#if ANDROID
    internal AndroidGetJavaVMFn AndroidGetJavaVM { get; private set; }
#endif
}
