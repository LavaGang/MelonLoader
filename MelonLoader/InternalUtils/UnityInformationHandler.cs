using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using AssetsTools.NET;
using AssetsTools.NET.Extra;
using MelonLoader.Logging;
using MelonLoader.Utils;
using UnityVersion = AssetRipper.Primitives.UnityVersion;

namespace MelonLoader.InternalUtils
{
    public static class UnityInformationHandler
    {
        private const string DefaultInfo = "UNKNOWN";

        public static string GameName { get; private set; }
        public static string GameDeveloper { get; private set; }
        public static UnityVersion EngineVersion { get; private set; }
        public static string GameVersion { get; private set; }

        private static UnityVersion TryParse(string version)
        {
            UnityVersion returnval = UnityVersion.MinVersion;
            try
            {
                returnval = UnityVersion.Parse(version);
            }
            catch (Exception ex)
            {
                MelonDebug.Error(ex.ToString());
                returnval = UnityVersion.MinVersion;
            }
            return returnval;
        }

        internal static void Setup()
        {
            string gameDataPath = MelonEnvironment.UnityGameDataDirectory;

            if (!string.IsNullOrEmpty(LoaderConfig.Current.UnityEngine.VersionOverride))
                EngineVersion = TryParse(LoaderConfig.Current.UnityEngine.VersionOverride);

            try
            {
                AssetsManager assetsManager = new AssetsManager();
                ReadGameInfo(assetsManager, gameDataPath);
                assetsManager.UnloadAll();
            }
            catch (Exception ex)
            {
                MelonDebug.Error(ex.ToString());
            }

#if !ANDROID // app.info doesn't exist on Android
            if (string.IsNullOrEmpty(GameDeveloper)
                || string.IsNullOrEmpty(GameName))
                ReadGameInfoFallback();
#endif

            if (EngineVersion == UnityVersion.MinVersion)
                EngineVersion = ReadVersionFallback(gameDataPath);

            if (string.IsNullOrEmpty(GameDeveloper))
                GameDeveloper = DefaultInfo;
            if (string.IsNullOrEmpty(GameName))
                GameName = DefaultInfo;
            if (string.IsNullOrEmpty(GameVersion))
                GameVersion = DefaultInfo;

            MelonLogger.WriteLine(ColorARGB.Magenta);
            MelonLogger.Msg($"Game Name: {GameName}");
            MelonLogger.Msg($"Game Developer: {GameDeveloper}");
            MelonLogger.Msg($"Unity Version: {EngineVersion}");
            MelonLogger.Msg($"Game Version: {GameVersion}");
            MelonLogger.WriteLine(ColorARGB.Magenta);
            MelonLogger.WriteSpacer();
        }

        private static void ReadGameInfo(AssetsManager assetsManager, string gameDataPath)
        {
            AssetsFileInstance instance = null;
            try
            {
                string bundlePath = Path.Combine(gameDataPath, "globalgamemanagers");
                if (!FileExists(bundlePath))
                    bundlePath = Path.Combine(gameDataPath, "mainData");

                if (!FileExists(bundlePath))
                {
                    bundlePath = Path.Combine(gameDataPath, "data.unity3d");
                    if (!FileExists(bundlePath))
                        return;

#if !ANDROID
                    BundleFileInstance bundleFile = assetsManager.LoadBundleFile(bundlePath);
#else
                    Stream bundleStream = APKAssetManager.GetAssetStream(bundlePath);
                    BundleFileInstance bundleFile = assetsManager.LoadBundleFile(bundleStream, bundlePath);
#endif
                    instance = assetsManager.LoadAssetsFileFromBundle(bundleFile, "globalgamemanagers");
                }
                else
                {
#if !ANDROID
                    instance = assetsManager.LoadAssetsFile(bundlePath, true);
#else
                    Stream bundleStream = APKAssetManager.GetAssetStream(bundlePath);
                    instance = assetsManager.LoadAssetsFile(bundleStream, bundlePath, true);
#endif
                }

                if (instance == null)
                    return;

                assetsManager.LoadIncludedClassPackage();
                if (!instance.file.Metadata.TypeTreeEnabled)
                    assetsManager.LoadClassDatabaseFromPackage(instance.file.Metadata.UnityVersion);

                if (EngineVersion == UnityVersion.MinVersion)
                    EngineVersion = TryParse(instance.file.Metadata.UnityVersion);

                List<AssetFileInfo> assetFiles = instance.file.GetAssetsOfType(AssetClassID.PlayerSettings);
                if (assetFiles.Count > 0)
                {
                    AssetFileInfo playerSettings = assetFiles.First();

                    AssetTypeValueField playerSettings_baseField = assetsManager.GetBaseField(instance, playerSettings);
                    if (playerSettings_baseField != null)
                    {
                        AssetTypeValueField bundleVersion = playerSettings_baseField.Get("bundleVersion");
                        if (bundleVersion != null)
                            GameVersion = bundleVersion.AsString;

                        AssetTypeValueField companyName = playerSettings_baseField.Get("companyName");
                        if (companyName != null)
                            GameDeveloper = companyName.AsString;

                        AssetTypeValueField productName = playerSettings_baseField.Get("productName");
                        if (productName != null)
                            GameName = productName.AsString;
                    }
                    else
                    {
                        MelonLogger.Warning("Unable to find PlayerSettings in globalgamemanagers. Possible out-dated classdata.tpk present. Using fallback method.");
                    }
                }
            }
            catch (Exception ex)
            {
                MelonDebug.Error(ex.ToString());
            }
            if (instance != null)
                instance.file.Close();
        }

        private static void ReadGameInfoFallback()
        {
            try
            {
                string appInfoFilePath = Path.Combine(MelonEnvironment.UnityGameDataDirectory, "app.info");
                if (!File.Exists(appInfoFilePath))
                    return;

                string[] filestr = File.ReadAllLines(appInfoFilePath);
                if ((filestr == null) || (filestr.Length < 2))
                    return;

                if (string.IsNullOrEmpty(GameDeveloper) && !string.IsNullOrEmpty(filestr[0]))
                    GameDeveloper = filestr[0];

                if (string.IsNullOrEmpty(GameName) && !string.IsNullOrEmpty(filestr[1]))
                    GameName = filestr[1];

            }
            catch (Exception ex)
            {
                MelonDebug.Error(ex.ToString());
            }
        }

        private static UnityVersion ReadVersionFallback(string gameDataPath)
        {
            if (Environment.OSVersion.Platform == PlatformID.Win32NT)
            {
                string unityPlayerPath = MelonEnvironment.UnityPlayerPath;

                if (string.IsNullOrEmpty(unityPlayerPath)
                    || !File.Exists(unityPlayerPath))
                    unityPlayerPath = MelonEnvironment.GameExecutablePath;

                var unityVer = FileVersionInfo.GetVersionInfo(unityPlayerPath);
                return TryParse(unityVer.FileVersion);
            }

            try
            {
                var globalgamemanagersPath = Path.Combine(gameDataPath, "globalgamemanagers");
                if (FileExists(globalgamemanagersPath))
                    return GetVersionFromGlobalGameManagers(FileReadAllBytes(globalgamemanagersPath));
            }
            catch (Exception ex)
            {
                MelonDebug.Error(ex.ToString());
            }

            try
            {
                var dataPath = Path.Combine(gameDataPath, "data.unity3d");
                if (FileExists(dataPath))
                    return GetVersionFromDataUnity3D(FileOpenRead(dataPath));
            }
            catch (Exception ex)
            {
                MelonDebug.Error(ex.ToString());
            }

            return UnityVersion.MinVersion;
        }

        private static UnityVersion GetVersionFromGlobalGameManagers(byte[] ggmBytes)
        {
            var verString = new StringBuilder();
            var idx = 0x14;
            while (ggmBytes[idx] != 0)
            {
                verString.Append(Convert.ToChar(ggmBytes[idx]));
                idx++;
            }

            Regex UnityVersionRegex = new Regex(@"^[0-9]+\.[0-9]+\.[0-9]+[abcfx][0-9]+$", RegexOptions.Compiled);
            string unityVer = verString.ToString();
            if (!UnityVersionRegex.IsMatch(unityVer))
            {
                idx = 0x30;
                verString = new StringBuilder();
                while (ggmBytes[idx] != 0)
                {
                    verString.Append(Convert.ToChar(ggmBytes[idx]));
                    idx++;
                }

                unityVer = verString.ToString().Trim();
            }

            return TryParse(unityVer);
        }

        private static UnityVersion GetVersionFromDataUnity3D(Stream fileStream)
        {
            var verString = new StringBuilder();

            if (fileStream.CanSeek)
                fileStream.Seek(0x12, SeekOrigin.Begin);
            else
            {
                if (fileStream.Read(new byte[0x12], 0, 0x12) != 0x12)
                    throw new("Failed to seek to 0x12 in data.unity3d");
            }

            while (true)
            {
                var read = fileStream.ReadByte();
                if (read == 0)
                    break;
                verString.Append(Convert.ToChar(read));
            }

            return TryParse(verString.ToString().Trim());
        }

        private static bool FileExists(string path)
        {
#if !ANDROID
            return File.Exists(path);
#else
            return APKAssetManager.DoesAssetExist(path);
#endif
        }

        private static byte[] FileReadAllBytes(string path)
        {
#if !ANDROID
            return File.ReadAllBytes(path);
#else
            return APKAssetManager.GetAssetBytes(path);
#endif
        }

        private static Stream FileOpenRead(string path)
        {
#if !ANDROID
            return File.OpenRead(path);
#else
            return APKAssetManager.GetAssetStream(path);
#endif
        }
    }
}
