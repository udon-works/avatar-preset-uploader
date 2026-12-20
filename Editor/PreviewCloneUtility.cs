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
        internal static GameObject CloneIntoPreviewScene(GameObject source, Scene destinationScene)
        {
            if (source == null) return null;
            var currentStage = StageUtility.GetCurrentStageHandle();
            if (!currentStage.IsValid() || currentStage.Equals(StageUtility.GetMainStageHandle()))
                throw new InvalidOperationException("An isolated preview Stage must be active before placing its clone.");
            if (!destinationScene.IsValid() || !EditorSceneManager.IsPreviewScene(destinationScene) ||
                StageUtility.GetStageHandle(destinationScene) != currentStage)
                throw new InvalidOperationException("The active preview Stage does not expose a valid destination Preview Scene.");
            return CloneIntoScene(source, destinationScene, currentStage);
        }

        internal static GameObject CloneIntoPreviewUtility(GameObject source, PreviewRenderUtility previewUtility)
        {
            if (source == null || previewUtility == null) return null;
            // The preview camera is assigned to the utility's private Scene; instantiate there
            // so ExecuteAlways callbacks run in the isolated destination instead of a main Scene.
            var destinationScene = previewUtility.camera.scene;
            if (!destinationScene.IsValid() || !EditorSceneManager.IsPreviewScene(destinationScene))
                throw new InvalidOperationException("PreviewRenderUtility did not expose a valid private Preview Scene through its camera.");
            return CloneIntoScene(source, destinationScene, default(StageHandle));
        }

        private static GameObject CloneIntoScene(GameObject source, Scene destinationScene, StageHandle expectedStage)
        {
            GameObject clone = null;
            try
            {
                clone = (GameObject)UnityEngine.Object.Instantiate(source, destinationScene);
                if (clone == null)
                    throw new InvalidOperationException("Unity did not create a preview clone.");
                bool stageMatches = !expectedStage.IsValid() || StageUtility.GetStageHandle(clone) == expectedStage;
                if (clone.scene != destinationScene || !stageMatches)
                {
                    var cloneStage = StageUtility.GetStageHandle(clone);
                    var currentStage = StageUtility.GetCurrentStageHandle();
                    throw new InvalidOperationException("Unity did not instantiate the preview clone into its isolated destination. " +
                        "Clone scene='" + clone.scene.name + "' (handle " + clone.scene.handle + ", valid " + clone.scene.IsValid() +
                        "), expected scene='" + destinationScene.name + "' (handle " + destinationScene.handle + "), exact scene match=" +
                        (clone.scene == destinationScene) + ", clone stage matches expected stage=" +
                        (expectedStage.IsValid() && cloneStage == expectedStage) + ", current stage matches clone=" + (cloneStage == currentStage) + ".");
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
