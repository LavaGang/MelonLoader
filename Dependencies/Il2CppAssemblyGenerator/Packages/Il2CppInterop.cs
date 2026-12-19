using Il2CppInterop.Common;
using MelonLoader.InternalUtils;
using MelonLoader.Utils;
using System.IO;
using System.Linq;

namespace MelonLoader.Il2CppAssemblyGenerator.Packages
{
    internal class Il2CppInterop : Models.ExecutablePackage
    {
        internal Il2CppInterop()
        {
            Version = typeof(IL2CPP).Assembly.CustomAttributes
                .Where(x => x.AttributeType.Name == "AssemblyInformationalVersionAttribute")
                .Select(x => x.ConstructorArguments[0].Value.ToString())
                .FirstOrDefault();

            Name = nameof(Il2CppInterop);
            Destination = Path.Combine(Core.BasePath, Name);
            OutputFolder = Path.Combine(Destination, "Il2CppAssemblies");
        }

        internal override bool ShouldSetup()
            => false;

        internal override bool Execute()
        {
            Core.Logger.Msg("Generating Interop Assemblies...");

#if !DEBUG
            try
#endif
            {
                var binaryPath = MelonEnvironment.Il2CppGameAssemblyPath;
                var metadataPath = Path.Combine(MelonEnvironment.Il2CppDataDirectory, "Metadata", "global-metadata.dat");
                var dataDirectory = MelonEnvironment.Il2CppDataDirectory; // not used for Android, but still required for the generator
                var unityVersion = UnityInformationHandler.EngineVersion.Major == 0 ? "" : UnityInformationHandler.EngineVersion.ToString();

#if ANDROID
                // we need to take the metadata out of the APK and put it in a temporary folder so that the generator can access it
                byte[] mdData = APKAssetManager.GetAssetBytes(metadataPath);
                string mdPath = Path.Combine(Core.BasePath, "global-metadata.dat");
                File.WriteAllBytes(mdPath, mdData);
                metadataPath = mdPath;
#endif

                var unstripDirectory = Core.unitydependencies.Destination;
                var success = BootstrapInterop.Library.Il2CppGenerate(
                    binaryPath, binaryPath.Length,
                    metadataPath, metadataPath.Length,
                    dataDirectory, dataDirectory.Length,
                    OutputFolder, OutputFolder.Length,
                    unstripDirectory, unstripDirectory.Length,
                    unityVersion, unityVersion.Length);

                if (success)
                {
                    Core.Logger.Msg("Interop Generation Complete!");
                }
                else
                {
                    Core.Logger.Error("Interop Generation Failed!");
                }
                return success;
            }
#if !DEBUG
            catch (System.Exception e)
            {
                Core.Logger.Error("Error Generating Interop Assemblies!", e);
                return false;
            }
#endif
        }
    }
}
