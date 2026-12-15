// Run outside a debugger. Windows may raise an exception on invalid handles
// under a debugger. See README.md for build instructions.
#define WIN32_LEAN_AND_MEAN
#define _WIN32_WINNT 0x0601
#include <windows.h>
#include <stdio.h>

typedef BOOL (WINAPI *CloseFn)(HANDLE);
extern CloseFn __cdecl ML_GetCloseHandleHook(HANDLE output, HANDLE error);
#define CHECK(test) do { \
    if (!(test)) { \
        fprintf(stderr, "line %d failed %s (error %lu)\n", __LINE__, #test, GetLastError()); \
        ExitProcess(1); \
    } \
} while (0)

static CloseFn filter;
static DWORD fls;
static LONG callbacks;
static HANDLE outPipe, errPipe;
static BOOL protectPipes;

static BOOL valid(HANDLE handle)
{
    DWORD flags;
    return GetHandleInformation(handle, &flags);
}

static VOID CALLBACK onExit(PVOID value)
{
    if (!value)
        return;
    if (protectPipes)
        CHECK(filter(outPipe) && filter(errPipe));
    CHECK(filter(value));
    CHECK(!valid(value) && GetLastError() == ERROR_INVALID_HANDLE);
    InterlockedIncrement(&callbacks);
}

static DWORD WINAPI worker(LPVOID unused)
{
    (void)unused;
    HANDLE event = CreateEventW(NULL, TRUE, FALSE, NULL);
    CHECK(event && FlsSetValue(fls, event));
    return 0;
}

static void checkPipe(HANDLE writer, HANDLE reader)
{
    DWORD count;
    char b = 0;
    CHECK(valid(writer));
    CHECK(WriteFile(writer, "Z", 1, &count, NULL) && count == 1);
    CHECK(ReadFile(reader, &b, 1, &count, NULL) && count == 1 && b == 'Z');
}

static void checkCleanup(BOOL protect)
{
    protectPipes = protect;
    callbacks = 0;
    fls = FlsAlloc(onExit);
    CHECK(fls != FLS_OUT_OF_INDEXES);
    for (int i = 0; i < 1000; i++)
    {
        HANDLE thread = CreateThread(NULL, 0, worker, NULL, 0, NULL);
        CHECK(thread && WaitForSingleObject(thread, 5000) == WAIT_OBJECT_0);
        CHECK(filter(thread) && !valid(thread));
    }
    CHECK(callbacks == 1000 && FlsFree(fls));
}

int main(void)
{
    HANDLE outRead, errRead;
    CHECK(CreatePipe(&outRead, &outPipe, NULL, 0));
    CHECK(CreatePipe(&errRead, &errPipe, NULL, 0));
    filter = ML_GetCloseHandleHook(NULL, NULL);
    CHECK(filter);
    CHECK(!filter(NULL) && GetLastError() == ERROR_INVALID_HANDLE);
    checkCleanup(FALSE);
    CHECK(ML_GetCloseHandleHook(INVALID_HANDLE_VALUE, INVALID_HANDLE_VALUE) == filter);
    CHECK(ML_GetCloseHandleHook(NULL, INVALID_HANDLE_VALUE) == filter);

    filter = ML_GetCloseHandleHook(NULL, errPipe);
    CHECK(filter && filter(errPipe) && valid(errPipe));
    CHECK(!filter(NULL) && GetLastError() == ERROR_INVALID_HANDLE);
    filter = ML_GetCloseHandleHook(outPipe, INVALID_HANDLE_VALUE);
    CHECK(filter && filter(outPipe) && valid(outPipe));
    // -1 is also the current process pseudo-handle. Match this OS's exact result.
    SetLastError(1234);
    BOOL expected = CloseHandle(INVALID_HANDLE_VALUE);
    DWORD expectedError = GetLastError();
    SetLastError(1234);
    BOOL actual = filter(INVALID_HANDLE_VALUE);
    DWORD actualError = GetLastError();
    CHECK(actual == expected && actualError == expectedError);
    filter = ML_GetCloseHandleHook(outPipe, outPipe);
    CHECK(filter && filter(outPipe) && valid(outPipe));
    filter = ML_GetCloseHandleHook(outPipe, errPipe);
    CHECK(filter);

    checkCleanup(TRUE);
    checkPipe(outPipe, outRead);
    checkPipe(errPipe, errRead);
    CHECK(CloseHandle(outPipe) && CloseHandle(errPipe));
    CHECK(CloseHandle(outRead) && CloseHandle(errRead));
    printf("PASS (%zu-bit) 1000 cleanup callbacks per console mode, ordinary and invalid handles, stdout and stderr pipes\n", sizeof(HANDLE)*8);
    return 0;
}
