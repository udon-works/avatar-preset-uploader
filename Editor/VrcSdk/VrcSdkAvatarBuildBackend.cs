using System;
using System.IO;
using System.Threading.Tasks;
using UnityEditor;
using UnityEngine;
using VRC.Core;
using VRC.SDK3A.Editor;
using VRC.SDKBase.Editor;

namespace UdonWorks.AvatarPresetUploader
{
    internal sealed class VrcSdkAvatarBuildBackend : IAvatarBuildBackend
    {
        private static bool building;

        public void ValidateTarget(UploadPlatform platform)
        {
            AvatarBuildTargetGuard.Validate(platform, EditorUserBuildSettings.activeBuildTarget);
            if (building) throw new InvalidOperationException("Avatar SDK builds are serialized; another build is already running.");
            if (!VRCSdkControlPanel.TryGetBuilder<IVRCSdkAvatarBuilderApi>(out var builder) || builder == null)
                throw new InvalidOperationException("The VRChat avatar SDK builder is unavailable. Open the SDK Control Panel and try again.");
            AvatarSdkBuildGuard.Validate(IsTestOrPublishBuild(), builder.BuildState == SdkBuildState.Idle);
        }

        public async Task<string> BuildAsync(GameObject avatar)
        {
            if (building) throw new InvalidOperationException("Avatar SDK builds are serialized; another build is already running.");
            if (avatar == null) throw new ArgumentNullException(nameof(avatar));
            if (!VRCSdkControlPanel.TryGetBuilder<IVRCSdkAvatarBuilderApi>(out var builder) || builder == null)
                throw new InvalidOperationException("The VRChat avatar SDK builder is unavailable. Open the SDK Control Panel and try again.");
            AvatarSdkBuildGuard.Validate(IsTestOrPublishBuild(), builder.BuildState == SdkBuildState.Idle);

            building = true;
            string artifactPath = null;
            string sdkError = null;
            EventHandler<object> started = (sender, target) => Debug.Log("VRChat SDK avatar build started: " + avatar.name);
            EventHandler<string> progress = (sender, message) => Debug.Log("VRChat SDK avatar build: " + message);
            EventHandler<string> finished = (sender, message) => Debug.Log("VRChat SDK avatar build finished: " + message);
            EventHandler<string> succeeded = (sender, message) => Debug.Log("VRChat SDK avatar build succeeded: " + message);
            EventHandler<string> failure = (sender, message) =>
            {
                sdkError = message;
                Debug.LogError("VRChat SDK avatar build failed: " + message);
            };
            try
            {
                builder.OnSdkBuildStart += started;
                builder.OnSdkBuildProgress += progress;
                builder.OnSdkBuildFinish += finished;
                builder.OnSdkBuildSuccess += succeeded;
                builder.OnSdkBuildError += failure;
                artifactPath = await builder.Build(avatar);
                if (!string.IsNullOrEmpty(sdkError))
                    throw new InvalidOperationException("The VRChat SDK reported a build error: " + sdkError);
                if (string.IsNullOrWhiteSpace(artifactPath) || !File.Exists(artifactPath))
                    throw new InvalidOperationException("The VRChat SDK returned without creating the build artifact.");
                return artifactPath;
            }
            finally
            {
                builder.OnSdkBuildStart -= started;
                builder.OnSdkBuildProgress -= progress;
                builder.OnSdkBuildFinish -= finished;
                builder.OnSdkBuildSuccess -= succeeded;
                builder.OnSdkBuildError -= failure;
                building = false;
            }
        }

        private static bool IsTestOrPublishBuild()
        {
            var activeBuildType = VRC_SdkBuilder.ActiveBuildType;
            return activeBuildType == VRC_SdkBuilder.BuildType.Test ||
                activeBuildType == VRC_SdkBuilder.BuildType.Publish;
        }
    }
}
