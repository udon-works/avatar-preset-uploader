using System;
using System.Collections.Generic;
using UnityEngine;

namespace UdonWorks.AvatarPresetUploader
{
    [Serializable]
    internal sealed class TransientObjectReference
    {
        public string key;
        public GameObject value;
    }

    // Kept as a HideAndDontSave object so Unity Undo can track references to objects in unsaved scenes.
    internal sealed class TransientObjectReferenceState : ScriptableObject
    {
        [SerializeField] List<TransientObjectReference> references = new List<TransientObjectReference>();

        internal IList<TransientObjectReference> References { get { return references; } }

        internal bool TryGet(string key, out GameObject value)
        {
            var entry = references.Find(item => item.key == key);
            if (entry == null)
            {
                value = null;
                return false;
            }
            value = entry.value;
            return true;
        }

        internal void Set(string key, GameObject value)
        {
            var entry = references.Find(item => item.key == key);
            if (entry == null)
            {
                references.Add(new TransientObjectReference { key = key, value = value });
                return;
            }
            entry.value = value;
        }

        internal void Remove(string key) { references.RemoveAll(item => item.key == key); }
    }
}
