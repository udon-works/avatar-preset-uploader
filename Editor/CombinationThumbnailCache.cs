using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace UdonWorks.AvatarPresetUploader
{
    internal sealed class CombinationThumbnailCache : IDisposable
    {
        private sealed class Entry { internal Texture2D texture; internal string label; }
        private const int MaximumEntries = 48;
        private readonly Dictionary<string, Entry> cache = new Dictionary<string, Entry>();
        private readonly LinkedList<string> recent = new LinkedList<string>();
        internal int Count { get { return cache.Count; } }

        internal Texture2D Get(string id, GameObject source, AvatarPresetSettings settings, CombinationRecord combination, out string label)
        {
            string key = BuildKey(id, source, settings, combination);
            Entry entry;
            if (cache.TryGetValue(key, out entry))
            {
                recent.Remove(key); recent.AddFirst(key); label = entry.label; return entry.texture;
            }
            Texture2D texture = source == null ? Placeholder("No source avatar") : Render(source, settings, combination);
            label = texture == null ? "Preview unavailable" : source == null ? "No source avatar" : "Rendered preview · DEMO";
            if (texture == null) texture = Placeholder(label);
            entry = new Entry { texture = texture, label = label };
            cache.Add(key, entry); recent.AddFirst(key);
            while (cache.Count > MaximumEntries)
            {
                string oldest = recent.Last.Value; recent.RemoveLast();
                var evicted = cache[oldest]; cache.Remove(oldest);
                if (evicted.texture != null) UnityEngine.Object.DestroyImmediate(evicted.texture);
            }
            return texture;
        }

        internal void Invalidate() { DisposeTextures(); }

        private static string BuildKey(string id, GameObject source, AvatarPresetSettings settings, CombinationRecord combination)
        {
            var sourceKey = source == null ? "none" : AvatarPresetSettings.GetObjectId(source);
            var optionKey = string.Join(",", combination.optionIds.OrderBy(x => x, StringComparer.Ordinal).ToArray());
            var targets = combination.optionIds.Select(settings.FindOption).Where(x => x != null)
                .SelectMany(x => x.targetIds).OrderBy(x => x, StringComparer.Ordinal);
            return sourceKey + "|" + id + "|" + optionKey + "|" + string.Join(";", targets.ToArray()) + "|" + (source == null ? "" : HierarchyKey(source.transform));
        }

        private static string HierarchyKey(Transform root)
        {
            var parts = new List<string>();
            foreach (var transform in root.GetComponentsInChildren<Transform>(true))
            {
                var renderer = transform.GetComponent<Renderer>();
                var mesh = transform.GetComponent<MeshFilter>();
                var skinned = transform.GetComponent<SkinnedMeshRenderer>();
                parts.Add(transform.name + ":" + transform.GetSiblingIndex() + ":" + transform.gameObject.activeSelf + ":" +
                    transform.localPosition + ":" + transform.localRotation + ":" + transform.localScale + ":" +
                    (mesh == null || mesh.sharedMesh == null ? "" : mesh.sharedMesh.GetInstanceID().ToString()) + ":" +
                    (skinned == null || skinned.sharedMesh == null ? "" : skinned.sharedMesh.GetInstanceID().ToString()) + ":" +
                    (renderer == null ? "" : renderer.GetType().Name + "/" + renderer.enabled + "/" + string.Join(",", renderer.sharedMaterials.Select(x => x == null ? "" : x.GetInstanceID().ToString()).ToArray())));
            }
            return string.Join("|", parts.ToArray());
        }

        private static Texture2D Render(GameObject source, AvatarPresetSettings settings, CombinationRecord combination)
        {
            Scene preview = default(Scene); Scene staging = default(Scene);
            Scene previousActive = SceneManager.GetActiveScene(); GameObject clone = null, cameraObject = null;
            RenderTexture target = null; Texture2D result = null; RenderTexture previousTarget = RenderTexture.active;
            try
            {
                preview = EditorSceneManager.NewPreviewScene();
                clone = PreviewCloneUtility.CloneInto(source, preview);
                if (clone == null) return null;
                ApplyTargets(source, clone, settings, combination);
                Bounds bounds;
                if (!TryGetBounds(clone, out bounds)) return null;

                // Keep the temporary camera out of the user's active/source Scene.
                staging = PreviewCloneUtility.CreateStagingScene(previousActive);
                cameraObject = new GameObject("Thumbnail camera (DEMO)") { hideFlags = HideFlags.HideAndDontSave };
                if (cameraObject.scene != staging) return null;
                EditorSceneManager.MoveGameObjectToScene(cameraObject, preview);
                if (cameraObject.scene != preview) return null;
                var camera = cameraObject.AddComponent<Camera>();
                camera.enabled = false; camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.12f, .14f, .18f, 1); camera.fieldOfView = 28f;
                float radius = Mathf.Max(.1f, bounds.extents.magnitude);
                camera.transform.position = bounds.center + new Vector3(0, radius * .05f, radius * 4.5f);
                camera.transform.LookAt(bounds.center + Vector3.up * bounds.extents.y * .15f);
                target = new RenderTexture(296, 136, 16, RenderTextureFormat.ARGB32);
                camera.targetTexture = target; camera.Render();
                RenderTexture.active = target;
                result = new Texture2D(296, 136, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, name = "Rendered avatar thumbnail · DEMO" };
                result.ReadPixels(new Rect(0, 0, 296, 136), 0, 0); result.Apply();
                return result;
            }
            catch (Exception exception)
            {
                if (result != null) UnityEngine.Object.DestroyImmediate(result);
                Debug.LogWarning("Avatar preset rendered thumbnail failed; a labeled placeholder will be used. " + exception.Message);
                return null;
            }
            finally
            {
                RenderTexture.active = previousTarget;
                try
                {
                    if (cameraObject != null) UnityEngine.Object.DestroyImmediate(cameraObject);
                }
                finally
                {
                    try
                    {
                        if (clone != null) UnityEngine.Object.DestroyImmediate(clone);
                    }
                    finally
                    {
                        try
                        {
                            if (target != null) { target.Release(); UnityEngine.Object.DestroyImmediate(target); }
                        }
                        finally
                        {
                            try { PreviewCloneUtility.CloseStagingScene(staging, previousActive); }
                            finally { if (preview.IsValid()) EditorSceneManager.ClosePreviewScene(preview); }
                        }
                    }
                }
            }
        }

        private static void ApplyTargets(GameObject source, GameObject clone, AvatarPresetSettings settings, CombinationRecord combination)
        {
            var states = new Dictionary<Transform, bool>();
            foreach (var option in settings.groups.SelectMany(x => x.options))
                foreach (var targetId in option.targetIds)
                {
                    var target = AvatarPresetSettings.Resolve(targetId);
                    if (target == null || (target.transform != source.transform && !target.transform.IsChildOf(source.transform))) continue;
                    var mapped = PreviewCloneUtility.MapBySiblingIndices(source.transform, clone.transform, target.transform);
                    if (mapped == null) continue;
                    bool included; states.TryGetValue(mapped, out included);
                    states[mapped] = included || combination.optionIds.Contains(option.id);
                }
            foreach (var pair in states)
            {
                var original = PreviewCloneUtility.MapBySiblingIndices(clone.transform, source.transform, pair.Key);
                pair.Key.gameObject.SetActive(original != null && original.gameObject.activeSelf && pair.Value);
            }
        }

        private static bool TryGetBounds(GameObject root, out Bounds bounds)
        {
            var renderers = root.GetComponentsInChildren<Renderer>(true).Where(x => x.enabled).ToArray();
            if (renderers.Length == 0) { bounds = default(Bounds); return false; }
            bounds = renderers[0].bounds; for (int i = 1; i < renderers.Length; i++) bounds.Encapsulate(renderers[i].bounds); return true;
        }

        private static Texture2D Placeholder(string label)
        {
            var texture = new Texture2D(296, 136, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, name = label };
            var color = label == "No source avatar" ? new Color(.2f, .23f, .28f) : new Color(.34f, .18f, .16f);
            var pixels = Enumerable.Repeat(color, 296 * 136).ToArray(); texture.SetPixels(pixels); texture.Apply(); return texture;
        }

        private void DisposeTextures()
        {
            foreach (var entry in cache.Values) if (entry.texture != null) UnityEngine.Object.DestroyImmediate(entry.texture);
            cache.Clear(); recent.Clear();
        }

        public void Dispose()
        {
            DisposeTextures();
        }
    }
}
