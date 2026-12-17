## What's Changed:
* Bumped Bootstrap .NET version to 10
* Updated ``AsmResolver`` to ``6.0.1``
* Updated ``Il2CppInterop`` to ``1.6.0-ci.1191``
* Changed Portable Dotnet Handling to download from official Microsoft Sources
* Rewrote Forced Invariant CultureInfo to be toggled from Config
* Implemented ``--cpp2il.keepoutput`` launch option for keeping Cpp2IL output after generation is attempted
* Implemented support for MacOS on Arm64
* Implemented support for Windows and Linux on Arm64
* Implemented additional signatures to Il2CppInterop's Class::GetFieldDefaultValue Hook
* Implemented support for Nightly Cpp2IL builds when running under Arm64
* Implemented automatic use of Nightly Cpp2IL builds for games with Il2Cpp metadata newer than the pinned Cpp2IL release supports
* Improved RemoteAPI outage handling to report one warning instead of an error per host and retain cached Il2Cpp generation settings
* Fixed a race condition issue with the load order of Bootstrap/Proxy and UnityPlayer
* Fixed an issue with stale Cpp2IL output being reused for assembly generation
* Fixed an issue with Logging sometimes deleting the newest log instead of the oldest in rotation
* Fixed an issue with Melon Callback Registry not failing gracefully
* Fixed an issue with MacOS using the wrong NativeLibrary Load method resulting in unhandled exceptions
* Fixed an issue with .NET 6 Portable Tar Extraction throwing an End of File exception
* Fixed an issue with RegisterTypeInIl2Cpp and RegisterTypeInIl2CppWithInterfaces attributes not gracefully failing when exceptions are thrown
* Fixed an issue with MacOS host arguments not being read correctly
* Fixed an issue with MacOS not discovering the Unity app bundle correctly
* Fixed an issue with plthook on MacOS not applying chained-fixup correctly
* Fixed an issue with plthook application being used earlier than logging initialization resulting in lost error logs
* Fixed an issue with MelonEnvironment using an incorrect path for UnityPlayer and GameAssembly
* Fixed an issue with Arm64 MonoMod Detours weren't being used on MacOS
* Fixed an issue with MacOS module memory size overrunning the last mapped page
* Fixed an issue with Assembly Generator passing inherited DYLD_INSERT_LIBRARIES to child processes
* Fixed an issue with ClrMD detour sanity check breaking under MacOS
* Fixed an issue with plthook not allowing Non-ASCII path characters on Windows
* Fixed an issue with Assembly Resolver not pointing Il2CppSystem.Private.CoreLib to Il2Cppmscorlib for fallback
* Fixed an issue with Il2CppInterop XRef Cache was being used under Arm64
* Fixed an issue with Il2Cpp ICall Injector having the used detour picked up by garbage collection
* Fixed an issue with MelonPreferences using Entry Name as Category Name
* Fixed an issue with Bootstrap FileDownload not allowing No Content Length in Header
* Fixed an issue with should_save not being checked in MelonLogger.Msg
* Fixed an issue with skipStackTrace not being checked in MelonPreferences.CreateCategory
* Fixed an issue with Il2CppInterop Class::GetFieldDefaultValue Hook on newer Unity 6000.x builds
* Fixed an issue with Cpp2IL waiting for input after fatal errors
* Fixed an issue with Unity on Windows calling CloseHandle on Thread Cleanup resulting in crashes
* Fixed an issue with MelonPreferences mapping crashing on Il2Cpp when RectInt is stripped
- Changed default proxy on Windows from ``version.dll`` to ``winhttp.dll``
  - Wine and Steam Proton users will have to update their launch arguments if upgrading from previous versions

## Contributors:
* [ds5678](<https://github.com/ds5678>) made a contribution in [#1167](<https://github.com/LavaGang/MelonLoader/pull/1167>)
* [kkorenn](<https://github.com/kkorenn>) made a contribution in [#1174](<https://github.com/LavaGang/MelonLoader/pull/1174>)
* [batmanwarrior](<https://github.com/batmanwarrior>) made a contribution in [#1186](<https://github.com/LavaGang/MelonLoader/pull/1186>)
* [ifBars](<https://github.com/ifBars>) made a contribution in [#1193](<https://github.com/LavaGang/MelonLoader/pull/1193>)
* [JesseWV](<https://github.com/JesseWV>) made a contribution in [#1194](<https://github.com/LavaGang/MelonLoader/pull/1194>)
* [ObjectInSpace](<https://github.com/ObjectInSpace>) made a contribution in [#1195](<https://github.com/LavaGang/MelonLoader/pull/1195>)
* [johanntan](<https://github.com/johanntan>) made a contribution in [#1201](<https://github.com/LavaGang/MelonLoader/pull/1201>)
* [jweivy](https://github.com/jweivy) made a contribution in [#1215](<https://github.com/LavaGang/MelonLoader/pull/1215>) & [#1216](<https://github.com/LavaGang/MelonLoader/pull/1216>)
* [Ketlark](https://github.com/Ketlark) made a contribution in [#1219](<https://github.com/LavaGang/MelonLoader/pull/1219>), [#1220](<https://github.com/LavaGang/MelonLoader/pull/1220>), & [#1221](<https://github.com/LavaGang/MelonLoader/pull/1221>)
* [yutho-o](<https://github.com/yutho-o>) made a contribution in [#1226](<https://github.com/LavaGang/MelonLoader/pull/1226>)
* [armadavalor](<https://github.com/armadavalor>) made a contribution in [#1235](<https://github.com/LavaGang/MelonLoader/pull/1235>)
* [Jiritsuteki](<https://github.com/Jiritsuteki>) made a contribution in [#1240](<https://github.com/LavaGang/MelonLoader/pull/1240>)
* [glockyco](<https://github.com/glockyco>) made a contribution in [#1245](<https://github.com/LavaGang/MelonLoader/pull/1245>)
* [Flln1215](<https://github.com/Flln1215>) made a contribution in [#1247](<https://github.com/LavaGang/MelonLoader/pull/1247>)
* [Faecous](<https://github.com/Faecous>) made a contribution in [#1248](<https://github.com/LavaGang/MelonLoader/pull/1248>)
* [zedja123](<https://github.com/zedja123>) made a contribution in [#1249](<https://github.com/LavaGang/MelonLoader/pull/1249>)

**Full Changelog**: [CHANGELOG.md](<https://github.com/LavaGang/MelonLoader/blob/master/CHANGELOG.md>) | [v0.7.3...v0.7.4](<https://github.com/LavaGang/MelonLoader/compare/v0.7.3...v0.7.4>)
