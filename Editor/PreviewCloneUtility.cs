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
            GameObject clone = null;
            try
            {
                // Preview Scenes cannot be made active. Instantiate in the current regular
                // Scene, then move the root immediately into the isolated Preview Scene.
                clone = UnityEngine.Object.Instantiate(source);
                if (clone == null)
                    throw new InvalidOperationException("Unity did not create a preview clone.");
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
