// Unity can close handles from a TLS destructor after NativeAOT has detached
// the thread. Even entering a managed callback at that point can fail fast.
typedef void *Handle;
typedef int (__stdcall *CloseHandleFn)(Handle);
__declspec(dllimport) int __stdcall CloseHandle(Handle handle);

static Handle outputHandle;
static Handle errorHandle;

static int __stdcall HookCloseHandle(Handle handle)
{
    if (handle && (handle == outputHandle || handle == errorHandle))
        return 1;

    return CloseHandle(handle);
}

// Called once before publishing the hook to UnityPlayer.
CloseHandleFn __cdecl ML_GetCloseHandleHook(Handle output, Handle error)
{
    outputHandle = output == (Handle)-1 ? 0 : output;
    errorHandle = error == (Handle)-1 ? 0 : error;
    return HookCloseHandle;
}
