using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace UdonWorks.AvatarPresetUploader
{
    internal static class PreviewCloneUtility
    {
        internal const string TemporaryStagingAssetPrefix = "Assets/__APU_PreviewStaging_";
        private const string StagingSceneTemplateGuid = "57b8e32424d84319a9340da0e8c0a48a";

        internal static GameObject CloneIntoPreviewScene(GameObject source, Scene destinationScene)
        {
            if (source == null) return null;
            var currentStage = StageUtility.GetCurrentStageHandle();
            if (!currentStage.IsValid() || currentStage.Equals(StageUtility.GetMainStageHandle()))
                throw new InvalidOperationException("An isolated preview Stage must be active before placing its clone.");
            if (!destinationScene.IsValid() || !EditorSceneManager.IsPreviewScene(destinationScene) ||
                StageUtility.GetStageHandle(destinationScene) != currentStage)
                throw new InvalidOperationException("The active preview Stage does not expose a valid destination Preview Scene.");
            return CloneIntoIsolatedStaging(source,
                clone => SceneManager.MoveGameObjectToScene(clone, destinationScene),
                clone => clone.scene == destinationScene && StageUtility.GetStageHandle(clone) == currentStage,
                destinationScene);
        }

        internal static GameObject CloneIntoPreviewUtility(GameObject source, PreviewRenderUtility previewUtility)
        {
            if (source == null || previewUtility == null) return null;
            return CloneIntoIsolatedStaging(source, previewUtility.AddSingleGO,
                clone => clone.scene.IsValid() && EditorSceneManager.IsPreviewScene(clone.scene), default(Scene));
        }

        private static GameObject CloneIntoIsolatedStaging(GameObject source, Action<GameObject> place,
            Func<GameObject, bool> destinationCheck, Scene expectedScene)
        {
            var previousActive = SceneManager.GetActiveScene();
            Scene staging = default(Scene);
            GameObject clone = null;
            try
            {
                staging = CreateStagingScene(previousActive);
                // Preview Scenes cannot be made active. Instantiate in a disposable regular
                // Scene so the user's source Scene never receives the transient clone.
                clone = UnityEngine.Object.Instantiate(source);
                if (clone == null)
                    throw new InvalidOperationException("Unity did not create a preview clone.");
                if (clone.scene != staging)
                    throw new InvalidOperationException("Unity did not instantiate the preview clone into its staging Scene.");
                place(clone);
                if (!destinationCheck(clone))
                {
                    var cloneStage = StageUtility.GetStageHandle(clone);
                    var currentStage = StageUtility.GetCurrentStageHandle();
                    throw new InvalidOperationException("Unity did not place the preview clone into its isolated destination. " +
                        "Clone scene='" + clone.scene.name + "' (handle " + clone.scene.handle + ", valid " + clone.scene.IsValid() +
                        "), expected scene='" + expectedScene.name + "' (handle " + expectedScene.handle + "), exact scene match=" +
                        (clone.scene == expectedScene) + ", clone stage matches current stage=" + (cloneStage == currentStage) + ".");
                }
                clone.hideFlags = HideFlags.DontSave;
                foreach (var behaviour in clone.GetComponentsInChildren<Behaviour>(true))
                    if (!(behaviour is Light)) behaviour.enabled = false;
                foreach (var collider in clone.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
                foreach (var particles in clone.GetComponentsInChildren<ParticleSystem>(true)) particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                return clone;
            }
            catch
            {
                if (clone != null) UnityEngine.Object.DestroyImmediate(clone);
                throw;
            }
            finally
            {
                CloseStagingScene(staging, previousActive);
            }
        }

        internal static Scene CreateStagingScene(Scene previousActive)
        {
            Scene staging = default(Scene);
            string stagingAssetPath = TemporaryStagingAssetPrefix + Guid.NewGuid().ToString("N") + ".unity";
            try
            {
                // Runtime SceneManager.CreateScene is not supported in Edit mode, and
                // EditorSceneManager.NewScene may reject an untitled unsaved current Scene.
                string templatePath = AssetDatabase.GUIDToAssetPath(StagingSceneTemplateGuid);
                if (string.IsNullOrEmpty(templatePath) || !AssetDatabase.CopyAsset(templatePath, stagingAssetPath))
                    throw new InvalidOperationException("Could not prepare the temporary preview staging Scene asset.");
                staging = EditorSceneManager.OpenScene(stagingAssetPath, OpenSceneMode.Additive);
                if (!staging.IsValid() || !SceneManager.SetActiveScene(staging))
                    throw new InvalidOperationException("Could not activate the temporary preview staging Scene.");
                return staging;
            }
            catch
            {
                if (!staging.IsValid()) staging = SceneManager.GetSceneByPath(stagingAssetPath);
                if (staging.IsValid()) CloseStagingScene(staging, previousActive);
                else DeleteStagingAsset(stagingAssetPath);
                throw;
            }
        }

        internal static void CloseStagingScene(Scene staging, Scene previousActive)
        {
            if (!staging.IsValid()) return;
            string stagingAssetPath = staging.path;
            try
            {
                if (previousActive.IsValid() && SceneManager.GetActiveScene() != previousActive &&
                    !SceneManager.SetActiveScene(previousActive))
                    Debug.LogError("Could not restore the previously active Scene after preview staging.");
            }
            finally
            {
                bool closed = false;
                try
                {
                    closed = !staging.IsValid() || EditorSceneManager.CloseScene(staging, true);
                    if (!closed) Debug.LogError("Could not close the temporary preview staging Scene.");
                }
                catch (Exception exception)
                {
                    Debug.LogException(exception);
                }
                finally
                {
                    if (closed) DeleteStagingAsset(stagingAssetPath);
                }
            }
        }

        private static void DeleteStagingAsset(string path)
        {
            if (string.IsNullOrEmpty(path) || !path.StartsWith(TemporaryStagingAssetPrefix, StringComparison.Ordinal) ||
                !path.EndsWith(".unity", StringComparison.Ordinal)) return;
            if (AssetDatabase.LoadMainAssetAtPath(path) != null && !AssetDatabase.DeleteAsset(path))
                Debug.LogError("Could not delete the temporary preview staging Scene asset: " + path);
        }

        internal static Transform MapBySiblingIndices(Transform sourceRoot, Transform cloneRoot, Transform target)
        {
            var indices = new Stack<int>(); var current = target;
            while (current != sourceRoot)
            {
                if (current == null || current.parent == null) return null;
                indices.Push(current.GetSiblingIndex()); current = current.parent;
            }
            current = cloneRoot;
            while (indices.Count > 0)
            {
                int index = indices.Pop();
                if (index >= current.childCount) return null;
                current = current.GetChild(index);
            }
            return current;
        }
    }
}
