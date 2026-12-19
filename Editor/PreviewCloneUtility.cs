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
            return CloneAndPlace(source,
                StageUtility.PlaceGameObjectInCurrentStage,
                clone => clone.scene == destinationScene && StageUtility.GetStageHandle(clone) == currentStage,
                destinationScene);
        }

        internal static GameObject CloneIntoPreviewUtility(GameObject source, PreviewRenderUtility previewUtility)
        {
            if (source == null || previewUtility == null) return null;
            return CloneAndPlace(source, previewUtility.AddSingleGO,
                clone => clone.scene.IsValid() && EditorSceneManager.IsPreviewScene(clone.scene), default(Scene));
        }

        private static GameObject CloneAndPlace(GameObject source, Action<GameObject> place,
            Func<GameObject, bool> destinationCheck, Scene expectedScene)
        {
            GameObject clone = null;
            try
            {
                // Unity's 2022.3 PreviewSceneStage destination becomes invalid if an additive
                // regular Scene is opened while the stage is active. Instantiate in the current
                // Scene and transfer synchronously to the isolated destination.
                clone = UnityEngine.Object.Instantiate(source);
                if (clone == null)
                    throw new InvalidOperationException("Unity did not create a preview clone.");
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
