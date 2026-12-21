using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace UdonWorks.AvatarPresetUploader
{
    internal sealed class CombinationPreviewStage : PreviewSceneStage
    {
        private GameObject source;
        private AvatarPresetSettings settings;
        private HashSet<string> includedOptionIds;
        private GameObject previewRoot;
        private string stageName;
        internal GameObject PreviewRoot { get { return previewRoot; } }
        internal UnityEngine.SceneManagement.Scene PreviewScene { get { return scene; } }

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
            return true;
        }

        internal void CreatePreviewContent()
        {
            if (source == null || !scene.IsValid()) return;
            if (StageUtility.GetCurrentStage() != this)
                throw new System.InvalidOperationException("The preview stage must finish opening before its clone is placed.");
            previewRoot = PreviewCloneUtility.CloneIntoPreviewScene(source, scene);
            if (previewRoot == null) return;
            previewRoot.name = source.name + " [isolated preview]";
            ApplySelection();
            var view = SceneView.lastActiveSceneView;
            if (view != null) { view.pivot = previewRoot.transform.position; view.size = 3f; view.Repaint(); }
        }

        internal void UpdateSelection(IEnumerable<string> included, string name)
        {
            includedOptionIds = new HashSet<string>(included);
            stageName = "Preview (DEMO): " + name;
            if (previewRoot != null) ApplySelection();
            var view = SceneView.lastActiveSceneView;
            if (view != null) view.Repaint();
        }

        private void ApplySelection()
        {
            var targetStates = new Dictionary<Transform, bool>();
            foreach (var group in settings.groups)
            {
                foreach (var option in group.options)
                {
                    for (int targetIndex = 0; targetIndex < option.targetIds.Count; targetIndex++)
                    {
                        var target = settings.GetOptionTarget(option, targetIndex);
                        if (target == null || (target.transform != source.transform && !target.transform.IsChildOf(source.transform))) continue;
                        var mapped = PreviewCloneUtility.MapBySiblingIndices(source.transform, previewRoot.transform, target.transform);
                        if (mapped == null) continue;
                        bool included; targetStates.TryGetValue(mapped, out included);
                        targetStates[mapped] = included || includedOptionIds.Contains(option.id);
                    }
                }
            }
            foreach (var target in targetStates)
            {
                var original = PreviewCloneUtility.MapBySiblingIndices(previewRoot.transform, source.transform, target.Key);
                target.Key.gameObject.SetActive(original != null && original.gameObject.activeSelf && target.Value);
            }
        }

        protected override void OnCloseStage()
        {
            if (previewRoot != null) Object.DestroyImmediate(previewRoot);
            previewRoot = null;
            base.OnCloseStage();
        }
    }
}
