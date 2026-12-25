using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Object = UnityEngine.Object;

namespace UdonWorks.AvatarPresetUploader.Tests
{
    public sealed class IsolatedAvatarGenerationTests
    {
        private AvatarPresetSettings settings;
        private Scene sourceScene;
        private GameObject source;

        [SetUp]
        public void SetUp()
        {
            settings = ScriptableObject.CreateInstance<AvatarPresetSettings>();
            sourceScene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
            source = new GameObject("Avatar");
            SceneManager.MoveGameObjectToScene(source, sourceScene);
            Assert.That(settings.SetAvatarRoot(source, out var reason), Is.True, reason);
        }

        [TearDown]
        public void TearDown()
        {
            if (sourceScene.IsValid() && sourceScene.isLoaded) EditorSceneManager.CloseScene(sourceScene, true);
            if (settings != null) Object.DestroyImmediate(settings);
        }

        [Test]
        public void DuplicateNamesMapByHierarchyAndOnlyExcludedTargetIsRemoved()
        {
            var first = new GameObject("Duplicate"); first.transform.SetParent(source.transform);
            var second = new GameObject("Duplicate"); second.transform.SetParent(source.transform);
            var included = AddOption("included", first);
            AddOption("excluded", second);
            EditorSceneManager.MarkSceneClean(sourceScene);

            using (var generated = IsolatedAvatarGeneration.Create(settings, new[] { included.id }))
            {
                Assert.That(generated.Root.transform.Find("Duplicate"), Is.Not.Null);
                Assert.That(generated.Root.transform.childCount, Is.EqualTo(1));
                Assert.That(generated.Root.scene, Is.Not.EqualTo(sourceScene));
            }
            Assert.That(source.transform.childCount, Is.EqualTo(2));
            Assert.That(sourceScene.isDirty, Is.False);
        }

        [Test]
        public void SharedTargetRemainsWhenAnyOwningOptionIsIncluded()
        {
            var shared = new GameObject("Shared"); shared.transform.SetParent(source.transform);
            var keep = AddOption("keep", shared);
            AddOption("also owns", shared);

            using (var generated = IsolatedAvatarGeneration.Create(settings, new[] { keep.id }))
                Assert.That(generated.Root.transform.Find("Shared"), Is.Not.Null);
        }

        [Test]
        public void ExcludedParentRemovalRemovesNestedSubtrees()
        {
            var parent = new GameObject("Parent"); parent.transform.SetParent(source.transform);
            var child = new GameObject("Child"); child.transform.SetParent(parent.transform);
            AddOption("parent option", parent);
            AddOption("child option", child);

            using (var generated = IsolatedAvatarGeneration.Create(settings, Array.Empty<string>()))
                Assert.That(generated.Root.transform.childCount, Is.Zero);
        }

        [Test]
        public void IncludedDescendantUnderExcludedTargetFailsClosed()
        {
            var parent = new GameObject("Parent"); parent.transform.SetParent(source.transform);
            var child = new GameObject("Child"); child.transform.SetParent(parent.transform);
            AddOption("parent option", parent);
            var included = AddOption("child option", child);

            Assert.Throws<InvalidOperationException>(() => IsolatedAvatarGeneration.Create(settings, new[] { included.id }));
        }

        [Test]
        public void RootRemovalFailsClosedAndUnregisteredObjectsAreRetained()
        {
            var unregistered = new GameObject("Unregistered"); unregistered.transform.SetParent(source.transform);
            var excluded = new GameObject("Excluded"); excluded.transform.SetParent(source.transform);
            AddOption("excluded", excluded);
            using (var generated = IsolatedAvatarGeneration.Create(settings, Array.Empty<string>()))
                Assert.That(generated.Root.transform.Find("Unregistered"), Is.Not.Null);

            var rootOption = new PresetOption { id = "root" };
            rootOption.targetIds.Add("");
            settings.groups.Add(new FeatureGroup { options = { rootOption } });
            Assert.That(settings.SetOptionTarget(rootOption, 0, source, out var reason), Is.True, reason);
            Assert.Throws<InvalidOperationException>(() => IsolatedAvatarGeneration.Create(settings, Array.Empty<string>()));
        }

        [Test]
        public void UnresolvedNonemptyReferenceFailsBeforeCloneAndSourceIsUnchanged()
        {
            var option = new PresetOption { id = "lost" };
            option.targetIds.Add("GlobalObjectId_V1-2-3-4-5");
            settings.groups.Add(new FeatureGroup { options = { option } });
            EditorSceneManager.MarkSceneClean(sourceScene);

            Assert.Throws<InvalidOperationException>(() => IsolatedAvatarGeneration.Create(settings, Array.Empty<string>()));
            Assert.That(sourceScene.isDirty, Is.False);
            Assert.That(source.transform.childCount, Is.Zero);
        }

        [Test]
        public void SourceActiveStatesAndComponentEnabledStatesArePreserved()
        {
            source.SetActive(false);
            var child = new GameObject("Child"); child.transform.SetParent(source.transform);
            var behaviour = child.AddComponent<ProbeBehaviour>(); behaviour.enabled = true;
            var light = child.AddComponent<Light>(); light.enabled = false;
            EditorSceneManager.MarkSceneClean(sourceScene);

            using (var generated = IsolatedAvatarGeneration.Create(settings, Array.Empty<string>()))
            {
                var cloneBehaviour = generated.Root.GetComponentInChildren<ProbeBehaviour>(true);
                var cloneLight = generated.Root.GetComponentInChildren<Light>(true);
                Assert.That(generated.Root.activeSelf, Is.False);
                Assert.That(cloneBehaviour.enabled, Is.True);
                Assert.That(cloneLight.enabled, Is.False);
            }
            Assert.That(source.activeSelf, Is.False);
            Assert.That(behaviour.enabled, Is.True);
            Assert.That(light.enabled, Is.False);
            Assert.That(sourceScene.isDirty, Is.False);
        }

        [Test]
        public void AlreadyDirtySourceSceneRemainsDirtyAfterGeneration()
        {
            var child = new GameObject("Unregistered"); child.transform.SetParent(source.transform);
            EditorSceneManager.MarkSceneDirty(sourceScene);
            Assert.That(sourceScene.isDirty, Is.True);

            using (IsolatedAvatarGeneration.Create(settings, Array.Empty<string>())) { }

            Assert.That(sourceScene.isDirty, Is.True);
            Assert.That(source.transform.Find("Unregistered"), Is.Not.Null);
        }

        [Test]
        public void PrefabAssetAndItsTargetRemainUnchanged()
        {
            var child = new GameObject("Prefab option"); child.transform.SetParent(source.transform);
            string folder = "Assets/" + "APUGenerationTest_" + Guid.NewGuid().ToString("N");
            string assetsRoot = Path.GetFullPath("Assets") + Path.DirectorySeparatorChar;
            Assert.That(Path.GetFullPath(folder).StartsWith(assetsRoot, StringComparison.OrdinalIgnoreCase), Is.True);
            Assert.That(AssetDatabase.CreateFolder("Assets", Path.GetFileName(folder)), Is.Not.Empty);
            string prefabPath = folder + "/Avatar.prefab";
            try
            {
                var prefab = PrefabUtility.SaveAsPrefabAsset(source, prefabPath);
                Assert.That(prefab, Is.Not.Null);
                Assert.That(settings.SetAvatarRoot(prefab, out var sourceReason), Is.True, sourceReason);
                var prefabTarget = prefab.transform.Find("Prefab option").gameObject;
                var excluded = AddOption("prefab option", prefabTarget);
                Assert.That(settings.GetOptionTarget(excluded, 0), Is.EqualTo(prefabTarget));

                using (var generated = IsolatedAvatarGeneration.Create(settings, Array.Empty<string>()))
                    Assert.That(generated.Root.transform.Find("Prefab option"), Is.Null);

                var reloaded = AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath);
                Assert.That(reloaded.transform.Find("Prefab option"), Is.Not.Null);
                Assert.That(EditorUtility.IsDirty(reloaded), Is.False);
            }
            finally
            {
                AssetDatabase.DeleteAsset(folder);
            }
        }

        [Test]
        public void BuildServiceDisposesGenerationAfterBackendFailure()
        {
            var option = AddOption("included", null);
            var combination = new CombinationRecord { optionIds = new System.Collections.Generic.List<string> { option.id } };
            var backend = new FakeBackend { throwOnBuild = true };

            Assert.ThrowsAsync<InvalidOperationException>(async () =>
                await AvatarBuildService.BuildAsync(settings, combination, UploadPlatform.Windows, backend));
            Assert.That(backend.BuildRoot, Is.Null);
            Assert.That(SceneManager.GetSceneByHandle(backend.BuildSceneHandle).IsValid(), Is.False,
                "The isolated destination must be closed when the backend fails.");
        }

        [Test]
        public void BuildServiceRejectsTargetMismatchBeforeInstantiating()
        {
            var combination = new CombinationRecord();
            var backend = new FakeBackend { rejectTarget = true };

            Assert.ThrowsAsync<InvalidOperationException>(async () =>
                await AvatarBuildService.BuildAsync(settings, combination, UploadPlatform.Android, backend));
            Assert.That(backend.BuildRoot, Is.Null);
            Assert.That(source.transform.childCount, Is.Zero);
        }

        [TestCase(UploadPlatform.Windows, BuildTarget.StandaloneWindows64)]
        [TestCase(UploadPlatform.Android, BuildTarget.Android)]
        [TestCase(UploadPlatform.IOS, BuildTarget.iOS)]
        public void PlatformGuardAcceptsOnlyTheMatchingUnityTarget(UploadPlatform platform, BuildTarget target)
        {
            Assert.DoesNotThrow(() => AvatarBuildTargetGuard.Validate(platform, target));
            var mismatch = platform == UploadPlatform.Windows ? BuildTarget.Android : BuildTarget.StandaloneWindows64;
            Assert.Throws<InvalidOperationException>(() => AvatarBuildTargetGuard.Validate(platform, mismatch));
        }

        [Test]
        public void BuildServiceReturnsOnlyAnExistingArtifact()
        {
            string tempRoot = Path.GetFullPath(Path.GetTempPath());
            string directory = Path.GetFullPath(Path.Combine(tempRoot, "apu-build-test-" + Guid.NewGuid().ToString("N")));
            Assert.That(directory.StartsWith(tempRoot.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar,
                StringComparison.OrdinalIgnoreCase), Is.True);
            Directory.CreateDirectory(directory);
            string artifact = Path.Combine(directory, "avatar.vrca");
            try
            {
                File.WriteAllBytes(artifact, new byte[] { 1 });
                var backend = new FakeBackend { artifactPath = artifact };
                var result = AvatarBuildService.BuildAsync(settings, new CombinationRecord(), UploadPlatform.Windows, backend)
                    .GetAwaiter().GetResult();
                Assert.That(result, Is.EqualTo(artifact));
                Assert.That(File.Exists(result), Is.True);
                Assert.That(backend.BuildRoot, Is.Null);
            }
            finally
            {
                if (Directory.Exists(directory)) Directory.Delete(directory, true);
            }
        }

        [Test]
        public void BuildServiceRejectsMissingArtifact()
        {
            var backend = new FakeBackend { artifactPath = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N")) };
            Assert.ThrowsAsync<InvalidOperationException>(async () =>
                await AvatarBuildService.BuildAsync(settings, new CombinationRecord(), UploadPlatform.Windows, backend));
            Assert.That(backend.BuildRoot, Is.Null);
        }

        private PresetOption AddOption(string id, GameObject target)
        {
            var option = new PresetOption { id = id };
            option.targetIds.Add("");
            settings.groups.Add(new FeatureGroup { options = { option } });
            if (target != null) Assert.That(settings.SetOptionTarget(option, 0, target, out var reason), Is.True, reason);
            return option;
        }

        private sealed class FakeBackend : IAvatarBuildBackend
        {
            internal GameObject BuildRoot;
            internal int BuildSceneHandle;
            internal bool throwOnBuild;
            internal bool rejectTarget;
            internal string artifactPath;
            public void ValidateTarget(UploadPlatform platform)
            {
                if (rejectTarget) throw new InvalidOperationException("target mismatch");
            }
            public Task<string> BuildAsync(GameObject avatar)
            {
                BuildRoot = avatar;
                BuildSceneHandle = avatar.scene.handle;
                if (throwOnBuild) throw new InvalidOperationException("fixture failure");
                return Task.FromResult(artifactPath);
            }
        }

        private sealed class ProbeBehaviour : MonoBehaviour { }
    }
}
