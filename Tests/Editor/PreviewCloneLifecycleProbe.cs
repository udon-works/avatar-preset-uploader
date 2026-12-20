using UnityEngine;
using UnityEngine.SceneManagement;

namespace UdonWorks.AvatarPresetUploader.Tests
{
    [ExecuteAlways]
    public sealed class PreviewCloneLifecycleProbe : MonoBehaviour
    {
        private static GameObject expectedSource;
        internal static int callbackCount;
        internal static int awakeCount;
        internal static int onEnableCount;
        internal static int onDisableCount;
        internal static bool callbacksUsedExpectedScene;
        internal static bool callbacksPreservedSourceState;
        internal static Scene lastCallbackScene;
        private static bool expectedSourceDirty;
        private static int expectedSourceRootCount;
        private static Scene expectedDestinationScene;
        internal static bool sourceWasDirtyDuringCallback;
        internal static int sourceRootCountDuringCallback;

        internal static void Arm(GameObject source, Scene destination, bool sourceDirty, int sourceRootCount)
        {
            expectedSource = source;
            expectedDestinationScene = destination;
            expectedSourceDirty = sourceDirty;
            expectedSourceRootCount = sourceRootCount;
            callbackCount = awakeCount = onEnableCount = onDisableCount = 0;
            callbacksUsedExpectedScene = true;
            callbacksPreservedSourceState = true;
            lastCallbackScene = default(Scene);
        }

        internal static void Disarm()
        {
            expectedSource = null;
            expectedDestinationScene = default(Scene);
            callbackCount = awakeCount = onEnableCount = onDisableCount = 0;
            callbacksUsedExpectedScene = true;
            callbacksPreservedSourceState = true;
            lastCallbackScene = default(Scene);
        }

        private void Awake()
        {
            RecordCallback();
            if (expectedSource != null && gameObject != expectedSource) awakeCount++;
        }

        private void OnEnable()
        {
            RecordCallback();
            if (expectedSource != null && gameObject != expectedSource) onEnableCount++;
        }

        private void OnDisable()
        {
            RecordCallback();
            if (expectedSource != null && gameObject != expectedSource) onDisableCount++;
        }

        private void RecordCallback()
        {
            if (expectedSource == null || gameObject == expectedSource) return;
            callbackCount++;
            lastCallbackScene = gameObject.scene;
            callbacksUsedExpectedScene &= expectedDestinationScene.IsValid()
                ? gameObject.scene == expectedDestinationScene
                : UnityEditor.SceneManagement.EditorSceneManager.IsPreviewScene(gameObject.scene);
            sourceWasDirtyDuringCallback = expectedSource.scene.isDirty;
            sourceRootCountDuringCallback = expectedSource.scene.rootCount;
            callbacksPreservedSourceState &= sourceWasDirtyDuringCallback == expectedSourceDirty &&
                sourceRootCountDuringCallback == expectedSourceRootCount;
        }
    }
}
