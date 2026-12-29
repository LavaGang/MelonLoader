using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using MelonLoader.Utils;
using Semver;

namespace MelonLoader.Il2CppAssemblyGenerator.Packages
{
    internal class Cpp2IL : Models.ExecutablePackage
    {
        internal static SemVersion NetCoreMinVersion = SemVersion.Parse("2022.1.0-pre-release.18");
        internal SemVersion VersionSem;

        internal static string _latestVersion = "2022.1.0-pre-release.21";

        // Newest IL2CPP metadata version that the _latestVersion release can read.
        private const int LatestReleaseMaxMetadataVersion = 106;

        private static string _nightlyVersion = "2022.1.0-pre-release.22";
        // Cpp2IL "development" CI run e57e5d5 (2026-11-28): reads metadata up to v108 (Unity 6000.6).
        private static string _nightlyRunId = "46156842681";

        // Declared after the nightly fields: static initializers run in order and the check logs them.
        private static bool _shouldUseNightly =
#if ARM64
            true;
#else
            GameNeedsNewerMetadataSupport();
#endif

        private static string ReleaseName =>
            MelonUtils.IsWindows ? "Windows" : MelonUtils.IsUnix ? "Linux" : "OSX";
		
        internal Cpp2IL()
        {
            bool IsUsingNightly = false;
            Version = LoaderConfig.Current.UnityEngine.ForceIl2CppDumperVersion;
#if !DEBUG
            if (string.IsNullOrEmpty(Version) || Version.Equals("0.0.0.0"))
                Version = RemoteAPI.GetRemoteOrCachedValue(
                    RemoteAPI.Info.ForceDumperVersion,
                    Config.Values.DumperVersion);
#endif
            if (string.IsNullOrEmpty(Version) || Version.Equals("0.0.0.0"))
            {
                if (!_shouldUseNightly)
                    Version = _latestVersion;
                else
                {
                    Version = _nightlyVersion;
                    IsUsingNightly = true;
                }
            }

            VersionSem = SemVersion.Parse(Version);

            Name = nameof(Cpp2IL);
            
            var filename = Name;
            if (MelonUtils.IsWindows)
                filename += ".exe";

            var baseFolder = Path.Combine(Core.BasePath, Name);
            Directory.CreateDirectory(baseFolder);
            
            if (IsUsingNightly)
            {
                Destination = baseFolder;
                
                ExeFilePath = Path.Combine(Destination, Name);
                if (MelonUtils.IsWindows)
                    ExeFilePath += ".exe";
                
                FilePath = Path.Combine(Core.BasePath, $"{Name}_{Version}.zip");
            }
            else
            {
                FilePath =
                    ExeFilePath =
                        Destination =
                            Path.Combine(baseFolder, filename);
            }

            OutputFolder = Path.Combine(baseFolder, "cpp2il_out");

            if (IsUsingNightly)
            {
                string downloadPackage = "Cpp2IL-net9-";
                if (MelonUtils.IsWindows)
                    downloadPackage += "win-";
                else if (MelonUtils.IsMac)
                    downloadPackage += "osx-";
                else
                    downloadPackage += "linux-";
#if ARM64
                downloadPackage += "arm64";
#else
                downloadPackage += "x64";
#endif
                downloadPackage += ".zip";
                URL =
                    $"https://nightly.link/SamboyCoding/{Name}/actions/runs/{_nightlyRunId}/{downloadPackage}";
            }
            else
            {
                URL =
                    $"https://github.com/SamboyCoding/{Name}/releases/download/{Version}/{Name}-{Version}-{ReleaseName}";
                if (MelonUtils.IsWindows)
                    URL += ".exe";
            }
        }

        // Unity 6000.5+ ships IL2CPP metadata newer than the pinned Cpp2IL release understands
        // ("Unsupported metadata version found! We support 23-106, got 108"). Such games need the nightly build.
        private static bool GameNeedsNewerMetadataSupport()
        {
            try
            {
                string metadataPath = Path.Combine(MelonEnvironment.Il2CppDataDirectory, "Metadata", "global-metadata.dat");
                if (!File.Exists(metadataPath))
                    return false;

                using var stream = File.OpenRead(metadataPath);
                using var reader = new BinaryReader(stream);
                if (stream.Length < 8 || reader.ReadUInt32() != 0xFAB11BAF)
                    return false; // Unknown or encrypted header: keep the default.

                int metadataVersion = reader.ReadInt32();
                if (metadataVersion <= LatestReleaseMaxMetadataVersion)
                    return false;

                Core.Logger.Msg($"Il2Cpp metadata v{metadataVersion} is newer than Cpp2IL {_latestVersion} supports (v{LatestReleaseMaxMetadataVersion}), using Cpp2IL nightly {_nightlyVersion} (run {_nightlyRunId})");
                return true;
            }
            catch
            {
                return false;
            }
        }

        internal override bool ShouldSetup()
        {
            if (!File.Exists(ExeFilePath))
                return true;

            return string.IsNullOrEmpty(Config.Values.DumperVersion)
                || !Config.Values.DumperVersion.Equals(Version);
        }

        internal override void Save()
            => Save(ref Config.Values.DumperVersion);

#if OSX
        internal override bool OnProcess()
        {
            bool processed = base.OnProcess();
            if (!processed)
                return false;

            // FilePath is the downloaded zip, which is removed once extracted; the executable is ExeFilePath.
            var process = Process.Start("chmod", $"+x \"{ExeFilePath}\"");
            process?.WaitForExit();
            if (process?.ExitCode != 0)
            {
                Core.Logger.Error($"Failed to set the needed permissions on Cpp2IL, please run the following command " +
                                  $"and try again: chmod +x {ExeFilePath}");
                return false;
            }
            return true;
        }
#endif

        internal override bool Execute()
            => Execute([
                MelonDebug.IsEnabled() ? "--verbose" : string.Empty,

                "--game-path",
#if OSX
                "\"" + MelonUtils.GetPathAncestor(Core.GameAssemblyPath, 3) + "\"",
#else
                "\"" + Path.GetDirectoryName(Core.GameAssemblyPath) + "\"",
#endif

                "--exe-name",
                "\"" + Process.GetCurrentProcess().ProcessName + "\"",

                "--output-as",
                "dummydll",

                "--use-processor",
                "attributeanalyzer",
                "attributeinjector",
                LoaderConfig.Current.UnityEngine.EnableCpp2ILCallAnalyzer ? "callanalyzer" : string.Empty,
                LoaderConfig.Current.UnityEngine.EnableCpp2ILNativeMethodDetector ? "nativemethoddetector" : string.Empty,
                //"deobfmap",
                //"stablenamer",

            ], false, new Dictionary<string, string>() {
                {"NO_COLOR", "1"},
            });
    }
}
