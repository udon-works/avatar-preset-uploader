using System;
using System.Collections.Generic;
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
            if (!SceneManager.SetActiveScene(destination))
            {
                Debug.LogWarning("Could not make the isolated preview Scene active; no clone was created.");
                return null;
            }

            GameObject clone = null;
            try
            {
                // In Unity 2022.3, ordinary Instantiate targets the active Scene. Switch first
                // so the source is never cloned into its own Scene and moved afterward.
                clone = Object.Instantiate(source);
                if (clone == null || clone.scene != destination)
                    throw new InvalidOperationException("Unity did not instantiate the preview clone into its destination Scene.");
                clone.hideFlags = HideFlags.DontSave;
                foreach (var behaviour in clone.GetComponentsInChildren<Behaviour>(true))
                    if (!(behaviour is Light) && !(behaviour is LODGroup)) behaviour.enabled = false;
                foreach (var collider in clone.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
                foreach (var particles in clone.GetComponentsInChildren<ParticleSystem>(true)) particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
                return clone;
            }
            catch
            {
                if (clone != null) Object.DestroyImmediate(clone);
                throw;
            }
            finally
            {
                if (previousActive.IsValid() && SceneManager.GetActiveScene() != previousActive &&
                    !SceneManager.SetActiveScene(previousActive))
                    Debug.LogError("Could not restore the previously active Scene after creating an isolated preview clone.");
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
