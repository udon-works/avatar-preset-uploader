using System;
using System.Collections.Generic;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace UdonWorks.AvatarPresetUploader
{
    internal static class PreviewCloneUtility
    {
        internal static GameObject CloneInto(GameObject source, Scene destination)
        {
            if (source == null || !destination.IsValid()) return null;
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
                if (clone.scene != destination)
                    EditorSceneManager.MoveGameObjectToScene(clone, destination);
                if (clone.scene != destination)
                    throw new InvalidOperationException("Unity did not move the preview clone into its destination Scene.");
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
            try
            {
                staging = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                if (!staging.IsValid() || !SceneManager.SetActiveScene(staging))
                    throw new InvalidOperationException("Could not activate the temporary preview staging Scene.");
                return staging;
            }
            catch
            {
                CloseStagingScene(staging, previousActive);
                throw;
            }
        }

        internal static void CloseStagingScene(Scene staging, Scene previousActive)
        {
            if (!staging.IsValid()) return;
            try
            {
                if (previousActive.IsValid() && SceneManager.GetActiveScene() != previousActive &&
                    !SceneManager.SetActiveScene(previousActive))
                    Debug.LogError("Could not restore the previously active Scene after preview staging.");
            }
            finally
            {
                if (staging.IsValid() && !EditorSceneManager.CloseScene(staging, true))
                    Debug.LogError("Could not close the temporary preview staging Scene.");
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
