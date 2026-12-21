using System.IO;
using System.Runtime.InteropServices;
using AssetRipper.Primitives;

namespace MelonLoader.Il2CppAssemblyGenerator.Packages
{
    internal class UnityDependencies : Models.PackageBase
    {
        internal UnityDependencies()
        {
            Name = nameof(UnityDependencies);
            Version = GetReleaseTag(InternalUtils.UnityInformationHandler.EngineVersion);

            //URL = $"https://github.com/LavaGang/MelonLoader.UnityDependencies/releases/download/{Version}/{PackageName}";

            URL = $"https://github.com/HerpDerpinstine/Herp.MelonLoader.UnityDependencies/releases/download/{Version}/{PackageName}";

            Destination = Path.Combine(Core.BasePath, Name);
            FilePath = Path.Combine(Core.BasePath, $"{Name}_{Version}.zip");
        }

        // China builds such as 2022.3.62f1c1 have no release of their own, so they use the global build's
        private static string GetReleaseTag(UnityVersion version)
            => version.Type == UnityVersionType.China
                ? $"{version.ToStringWithoutType()}f1"
                : version.ToString();

        // The class libraries and UnityEngine modules for the game's platform
        private static string PackageName
        {
            get
            {
                string platform = MelonUtils.IsWindows ? "Windows" : MelonUtils.IsMac ? "MacOS" : "Linux";
                string arch = RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
                return $"IL2CPP.{platform}.{arch}.zip";
            }
        }

        internal override bool ShouldSetup()
            => string.IsNullOrEmpty(Config.Values.UnityVersion)
            || !Config.Values.UnityVersion.Equals(Version);

        internal override void Save()
            => Save(ref Config.Values.UnityVersion);
    }
}
