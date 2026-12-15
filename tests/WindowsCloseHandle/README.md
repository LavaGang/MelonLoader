# Windows CloseHandle regression test

Run from this directory in a Visual Studio developer command prompt with the Windows SDK installed. Repeat with the x86 and x64 toolchains. Run outside a debugger because Windows can raise an exception for an invalid handle under a debugger.

```cmd
cl /nologo /W4 /WX /O2 /MT Check.c ..\..\MelonLoader.Bootstrap\Logging\CloseHandleHook.c /Fe:Check.exe
Check.exe
```

The test links the production filter and uses real Windows handles. It checks absent, invalid, shared and distinct output handles, pipe I/O, ordinary handle closure and error propagation. Each of 1,000 threads closes an event from a fiber-local storage cleanup callback. The test repeats with stdout and stderr protection, where each callback also attempts to close both protected pipes.

This checks the native filter in isolation. To check integration, run a Windows Unity game with debug logging. Confirm `Plt hooked CloseHandle successfully` both with the console enabled and with `--melonloader.hideconsole`. Check that output still works after Unity starts in the first case. For each configuration, monitor the game during normal activity and verify a normal close returns exit code zero.
