using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace UdonWorks.AvatarPresetUploader
{
    internal sealed class GeneratedAvatar : IDisposable
    {
        private Scene scene;

        internal GameObject Root { get; private set; }

        internal GeneratedAvatar(Scene scene, GameObject root)
        {
            this.scene = scene;
            Root = root;
        }

        public void Dispose()
        {
            if (scene.IsValid() && EditorSceneManager.IsPreviewScene(scene))
                EditorSceneManager.ClosePreviewScene(scene);
            Root = null;
            scene = default(Scene);
        }
    }

    internal static class IsolatedAvatarGeneration
    {
        internal static GeneratedAvatar Create(AvatarPresetSettings settings, IEnumerable<string> includedOptionIds)
        {
            if (settings == null) throw new ArgumentNullException(nameof(settings));
            var source = settings.AvatarRoot;
            if (source == null) throw new InvalidOperationException("A resolvable source avatar is required.");
            if (settings.HasUnresolvedAvatarRoot) throw new InvalidOperationException("The configured source avatar reference is unresolved.");

            var included = new HashSet<string>(includedOptionIds ?? Enumerable.Empty<string>(), StringComparer.Ordinal);
            var excludedTargets = ResolveTargets(settings, source.transform, included);
            Scene scene = default(Scene);
            GameObject clone = null;
            try
            {
                scene = EditorSceneManager.NewPreviewScene();
                if (PrefabUtility.IsPartOfPrefabAsset(source))
                {
                    clone = PrefabUtility.InstantiatePrefab(source, scene) as GameObject;
                    if (clone != null && PrefabUtility.IsPartOfPrefabInstance(clone))
                        PrefabUtility.UnpackPrefabInstance(clone, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
                }
                else
                {
                    clone = (GameObject)UnityEngine.Object.Instantiate(source, scene);
                }
                if (clone == null || clone.scene != scene)
                    throw new InvalidOperationException("Unity did not instantiate the avatar into the isolated generation Scene.");

                var mappedExcluded = new List<Transform>();
                foreach (var target in excludedTargets)
                {
                    var mapped = PreviewCloneUtility.MapBySiblingIndices(source.transform, clone.transform, target);
                    if (mapped == null)
                        throw new InvalidOperationException("A configured feature target could not be mapped into the generated avatar.");
                    mappedExcluded.Add(mapped);
                }

                var removalRoots = mappedExcluded.Where(excluded =>
                    !mappedExcluded.Any(other => other != excluded && excluded.IsChildOf(other))).ToList();
                foreach (var excluded in removalRoots)
                {
                    if (excluded == clone.transform)
                        throw new InvalidOperationException("The avatar root cannot be removed by a feature option.");
                    UnityEngine.Object.DestroyImmediate(excluded.gameObject);
                }

                return new GeneratedAvatar(scene, clone);
            }
            catch
            {
                if (scene.IsValid() && EditorSceneManager.IsPreviewScene(scene))
                    EditorSceneManager.ClosePreviewScene(scene);
                else if (clone != null)
                    UnityEngine.Object.DestroyImmediate(clone);
                throw;
            }
        }

        private static List<Transform> ResolveTargets(AvatarPresetSettings settings, Transform sourceRoot,
            HashSet<string> includedOptionIds)
        {
            var owners = new Dictionary<Transform, HashSet<string>>();
            foreach (var group in settings.groups.Where(group => group != null && group.options != null))
            foreach (var option in group.options.Where(option => option != null))
            {
                if (option.targetIds == null) continue;
                for (int index = 0; index < option.targetIds.Count; index++)
                {
                    string storedId = option.targetIds[index];
                    if (string.IsNullOrEmpty(storedId) && !settings.HasTransientOptionTarget(option, index)) continue;
                    if (settings.HasLostTransientOptionTarget(option, index))
                        throw new InvalidOperationException("A configured feature target was lost from the current Editor session.");
                    var target = settings.GetOptionTarget(option, index);
                    if (target == null)
                        throw new InvalidOperationException("A configured feature target reference cannot be resolved.");
                    if (target.transform == sourceRoot || !target.transform.IsChildOf(sourceRoot))
                        throw new InvalidOperationException("Every configured feature target must be a descendant of the source avatar root.");
                    HashSet<string> targetOwners;
                    if (!owners.TryGetValue(target.transform, out targetOwners))
                    {
                        targetOwners = new HashSet<string>(StringComparer.Ordinal);
                        owners.Add(target.transform, targetOwners);
                    }
                    targetOwners.Add(option.id);
                }
            }

            var excluded = owners.Where(pair => !pair.Value.Any(includedOptionIds.Contains))
                .Select(pair => pair.Key).ToList();
            foreach (var includedTarget in owners.Where(pair => pair.Value.Any(includedOptionIds.Contains)).Select(pair => pair.Key))
                if (excluded.Any(target => includedTarget.IsChildOf(target)))
                    throw new InvalidOperationException("An included feature target is nested under an excluded target; generation cannot infer the intended hierarchy.");
            return excluded;
        }
    }
}
