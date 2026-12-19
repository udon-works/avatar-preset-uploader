using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace UdonWorks.AvatarPresetUploader
{
    internal sealed class CombinationPreviewStage : PreviewSceneStage
    {
        private GameObject source;
        private AvatarPresetSettings settings;
        private HashSet<string> includedOptionIds;
        private GameObject previewRoot;
        private string stageName;

        internal void Initialize(GameObject source, AvatarPresetSettings settings, IEnumerable<string> included, string name)
        {
            this.source = source;
            this.settings = settings;
            includedOptionIds = new HashSet<string>(included);
            stageName = "Preview (DEMO): " + name;
        }

        protected override GUIContent CreateHeaderContent()
        {
            return new GUIContent(stageName, "Isolated non-destructive combination preview (DEMO)");
        }

        protected override bool OnOpenStage()
        {
            if (!base.OnOpenStage()) return false;
            if (source == null || !scene.IsValid()) return true;
            previewRoot = Object.Instantiate(source);
            previewRoot.name = source.name + " [isolated preview]";
            SceneManager.MoveGameObjectToScene(previewRoot, scene);
            previewRoot.hideFlags = HideFlags.DontSave;
            ApplySelection(source.transform, previewRoot.transform);
            var view = SceneView.lastActiveSceneView;
            if (view != null) { view.pivot = previewRoot.transform.position; view.size = 3f; view.Repaint(); }
            return true;
        }

        private void ApplySelection(Transform original, Transform clone)
        {
            var targetStates = new Dictionary<string, bool>();
            foreach (var group in settings.groups)
            {
                foreach (var option in group.options)
                {
                    foreach (var objectId in option.targetIds)
                    {
                        var target = AvatarPresetSettings.Resolve(objectId);
                        if (target == null || (target != original && !target.IsChildOf(original))) continue;
                        var targetPath = AvatarPresetUploaderWindow.RelativePath(original, target.transform);
                        bool included;
                        targetStates.TryGetValue(targetPath, out included);
                        targetStates[targetPath] = included || includedOptionIds.Contains(option.id);
                    }
                }
            }
            foreach (var targetState in targetStates)
            {
                var originalTarget = FindRelative(original, targetState.Key);
                var cloneTarget = FindRelative(clone, targetState.Key);
                if (cloneTarget != null && originalTarget != null)
                    cloneTarget.gameObject.SetActive(originalTarget.gameObject.activeSelf && targetState.Value);
            }
        }

        private static Transform FindRelative(Transform root, string path)
        {
            if (string.IsNullOrEmpty(path)) return root;
            var current = root;
            foreach (var part in path.Split('/'))
            {
                current = current.Find(part);
                if (current == null) return null;
            }
            return current;
        }

        protected override void OnCloseStage()
        {
            if (previewRoot != null) Object.DestroyImmediate(previewRoot);
            previewRoot = null;
            base.OnCloseStage();
        }
    }
}
