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
            var clone = Object.Instantiate(source, new InstantiateParameters { scene = destination });
            clone.hideFlags = HideFlags.DontSave;
            foreach (var behaviour in clone.GetComponentsInChildren<Behaviour>(true))
                if (!(behaviour is Light) && !(behaviour is LODGroup)) behaviour.enabled = false;
            foreach (var collider in clone.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            foreach (var particles in clone.GetComponentsInChildren<ParticleSystem>(true)) particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return clone;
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
