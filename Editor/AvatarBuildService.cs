using System;
using System.IO;
using System.Threading.Tasks;
using UnityEditor;

namespace UdonWorks.AvatarPresetUploader
{
    internal interface IAvatarBuildBackend
    {
        void ValidateTarget(UploadPlatform platform);
        Task<string> BuildAsync(UnityEngine.GameObject avatar);
    }

    internal static class AvatarBuildService
    {
        internal static async Task<string> BuildAsync(AvatarPresetSettings settings, CombinationRecord combination,
            UploadPlatform platform, IAvatarBuildBackend backend)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            if (combination == null) throw new ArgumentNullException(nameof(combination));
            if (backend == null) throw new ArgumentNullException(nameof(backend));
            backend.ValidateTarget(platform);

            using (var generated = IsolatedAvatarGeneration.Create(settings, combination.optionIds))
            {
                string artifactPath = await backend.BuildAsync(generated.Root);
                if (string.IsNullOrWhiteSpace(artifactPath) || !File.Exists(artifactPath))
                    throw new InvalidOperationException("The SDK build did not produce an artifact at the returned path.");
                return artifactPath;
            }
        }
    }

    internal static class AvatarBuildTargetGuard
    {
        internal static BuildTarget RequiredTarget(UploadPlatform platform)
        {
            switch (platform)
            {
                case UploadPlatform.Windows: return BuildTarget.StandaloneWindows64;
                case UploadPlatform.Android: return BuildTarget.Android;
                case UploadPlatform.IOS: return BuildTarget.iOS;
                default: throw new ArgumentOutOfRangeException(nameof(platform));
            }
        }

        internal static void Validate(UploadPlatform platform, BuildTarget activeTarget)
        {
            var required = RequiredTarget(platform);
            if (activeTarget != required)
                throw new InvalidOperationException("The active Unity build target is " + activeTarget +
                    "; switch it explicitly to " + required + " before building.");
        }
    }

    internal static class AvatarSdkBuildGuard
    {
        internal static void Validate(bool activeBuildTypeIsTestOrPublish, bool builderIsIdle)
        {
            if (activeBuildTypeIsTestOrPublish)
                throw new InvalidOperationException("The VRChat SDK is in Test or Publish mode; offline avatar builds are blocked.");
            if (!builderIsIdle)
                throw new InvalidOperationException("The VRChat SDK builder is not idle; wait for the current operation to finish.");
        }
    }
}
