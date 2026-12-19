<#
.SYNOPSIS
Builds MelonLoader for Android: the NativeAOT Bootstrap (libmain.so) and the managed projects.

.PARAMETER Configuration
Debug or Release.

.PARAMETER ApkDir
A decoded APK folder (apktool layout). When given, libmain.so goes to lib/arm64-v8a, the
MelonLoader folder is mirrored into assets/MelonLoader, and assets/melon_patch_date.txt is
bumped so the device copies the assets again.

.PARAMETER Logcat
Clear the device log and stream logcat once everything else is done (Ctrl+C to stop).
By default only MelonLoader, .NET runtime and crash output is shown.

.PARAMETER NoLogFilter
With -Logcat, show the full unfiltered log.

.EXAMPLE
./build-android.ps1
./build-android.ps1 -Configuration Release
./build-android.ps1 -ApkDir F:\Projects\LemonLoader\_rewrite_testing\android_2d_bw
./build-android.ps1 -SkipManaged -ApkDir ..\_rewrite_testing\android_2d_bw
./build-android.ps1 -SkipManaged -SkipBootstrap -Logcat
#>
param(
    [ValidateSet('Debug', 'Release')]
    [string]$Configuration = 'Debug',
    [string]$ApkDir,
    [switch]$SkipBootstrap,
    [switch]$SkipManaged,
    [switch]$Logcat,
    [switch]$NoLogFilter
)

$ErrorActionPreference = 'Stop'

$root = $PSScriptRoot
$rid = 'linux-bionic-arm64'
$out = Join-Path $root "Output\$Configuration\$rid"

# SolutionDir: projects include shared source through it, and it is unset outside a .sln build
# SkipPublishAfterBuild: the nested publish fails on SDK 11 (NETSDK1225) and would publish twice
$common = @(
    '-c', $Configuration,
    '-p:Platform=arm64',
    "-p:ForceRID=$rid",
    "-p:SolutionDir=$(($root -replace '\\', '/'))/",
    '-p:SkipPublishAfterBuild=true',
    '-nologo'
)

function Invoke-Dotnet {
    & dotnet @args
    if ($LASTEXITCODE -ne 0) { throw "dotnet $($args[0]) failed with exit code $LASTEXITCODE" }
}

if ($ApkDir) {
    $ApkDir = (Resolve-Path $ApkDir).Path
    if (-not (Test-Path (Join-Path $ApkDir 'AndroidManifest.xml'))) {
        throw "$ApkDir doesn't look like a decoded APK (no AndroidManifest.xml)"
    }
}

if (-not $SkipBootstrap) {
    if (-not $env:ANDROID_NDK_ROOT) { throw 'Set ANDROID_NDK_ROOT to an NDK r27 or newer' }
    # the NDK .cmd wrappers run from the project dir, which cmd skips when this is set
    Remove-Item Env:NoDefaultCurrentDirectoryInExePath -ErrorAction SilentlyContinue
}

if (-not $SkipManaged) {
    Write-Host "`n== Managed projects ($Configuration)" -ForegroundColor Cyan
    Invoke-Dotnet build (Join-Path $root 'MelonLoader.sln') @common
}

if (-not $SkipBootstrap) {
    Write-Host "`n== Bootstrap ($Configuration, $rid)" -ForegroundColor Cyan
    Invoke-Dotnet publish (Join-Path $root 'MelonLoader.Bootstrap\MelonLoader.Bootstrap.csproj') `
        -r $rid @common -p:DisableUnsupportedError=true -p:PublishAotUsingRuntimePack=true

    if (-not (Test-Path (Join-Path $out 'libmain.so'))) { throw "Build finished but $out\libmain.so is missing" }
}

if (-not ($SkipManaged -and $SkipBootstrap)) { Write-Host "`nBuilt into $out" -ForegroundColor Green }

if ($ApkDir) {
    Write-Host "`n== Copying to $ApkDir" -ForegroundColor Cyan

    $libDir = Join-Path $ApkDir 'lib\arm64-v8a'
    New-Item -ItemType Directory -Force $libDir | Out-Null
    Copy-Item (Join-Path $out 'libmain.so') $libDir -Force
    Write-Host "  lib/arm64-v8a/libmain.so"

    # /MIR also deletes files in assets/MelonLoader that the build no longer produces
    $assetsMl = Join-Path $ApkDir 'assets\MelonLoader'
    robocopy (Join-Path $out 'MelonLoader') $assetsMl /MIR /NFL /NDL /NJH /NJS /NP | Out-Null
    if ($LASTEXITCODE -ge 8) { throw "robocopy failed with exit code $LASTEXITCODE" }
    $global:LASTEXITCODE = 0
    Write-Host "  assets/MelonLoader"

    $stamp = (Get-Date).ToUniversalTime().ToString('yyyy-MM-ddTHH:mm:ssZ')
    [IO.File]::WriteAllText((Join-Path $ApkDir 'assets\melon_patch_date.txt'), $stamp)
    Write-Host "  assets/melon_patch_date.txt = $stamp"
}

if ($Logcat) {
    if (-not (Get-Command adb -ErrorAction SilentlyContinue)) { throw 'adb is not on PATH' }

    # MelonLoader: loader + redirected stdout/stderr, DOTNET: CoreCLR, the rest: native and Java crashes
    $filter = if ($NoLogFilter) { @() } else {
        @('-s', 'MelonLoader:V', 'DOTNET:V', 'CRASH:V', 'DEBUG:V', 'AndroidRuntime:E', 'libc:F')
    }

    Write-Host "`n== logcat$(if (-not $NoLogFilter) { ' (MelonLoader filter)' }), Ctrl+C to stop" -ForegroundColor Cyan
    & adb wait-for-device
    & adb logcat -c
    & adb logcat -v time @filter
}
