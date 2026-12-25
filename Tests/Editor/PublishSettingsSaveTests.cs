using System;
using System.Collections;
using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace UdonWorks.AvatarPresetUploader.Tests
{
    public sealed class PublishSettingsSaveTests
    {
        const string SettingsRoot = "Assets/AvatarPresetUploader";

        [Test]
        public void LoadOrCreateSavesOnlyNewSettingsAsset()
        {
            bool createdSettingsRoot;
            string folder = CreateTestFolder(out createdSettingsRoot);
            string settingsPath = folder + "/CreatedSettings.asset";
            string unrelatedPath = folder + "/UnrelatedSettings.asset";
            AvatarPresetSettings unrelated = CreatePersistentSettings(unrelatedPath, "unrelated-before-create");
            byte[] unrelatedBytes = File.ReadAllBytes(ToFilePath(unrelatedPath));
            unrelated.search = "unrelated-unsaved-create";
            EditorUtility.SetDirty(unrelated);
            AvatarPresetUploaderWindow window = null;
            Func<AvatarPresetSettings> previousFactory = AvatarPresetUploaderWindow.SettingsFactoryOverrideForTests;
            string previousPath = AvatarPresetUploaderWindow.SettingsPathOverrideForTests;
            try
            {
                AvatarPresetUploaderWindow.SettingsFactoryOverrideForTests = null;
                AvatarPresetUploaderWindow.SettingsPathOverrideForTests = settingsPath;
                window = ScriptableObject.CreateInstance<AvatarPresetUploaderWindow>();
                ShowWindow(window);

                AvatarPresetSettings created = AssetDatabase.LoadAssetAtPath<AvatarPresetSettings>(settingsPath);
                Assert.That(created, Is.Not.Null, "Window initialization creates settings at the test-owned path.");
                Assert.That(EditorUtility.IsPersistent(created), Is.True);
                Assert.That(File.ReadAllText(ToFilePath(settingsPath)), Does.Contain("Style"));
                Assert.That(EditorUtility.IsDirty(unrelated), Is.True,
                    "Creating window settings leaves a different dirty asset unsaved.");
                CollectionAssert.AreEqual(unrelatedBytes, File.ReadAllBytes(ToFilePath(unrelatedPath)),
                    "Initial creation does not change the unrelated asset file.");
            }
            finally
            {
                Cleanup(window, null, unrelated, folder, createdSettingsRoot, previousFactory, previousPath);
            }
        }

        [UnityTest]
        public IEnumerator DelayedSaveWritesOnlyPersistentWindowSettings()
        {
            bool createdSettingsRoot;
            string folder = CreateTestFolder(out createdSettingsRoot);
            string settingsPath = folder + "/WindowSettings.asset";
            string unrelatedPath = folder + "/UnrelatedSettings.asset";
            AvatarPresetSettings settings = CreatePersistentSettings(settingsPath, "target-before-delay");
            AvatarPresetSettings unrelated = CreatePersistentSettings(unrelatedPath, "unrelated-before-delay");
            byte[] unrelatedBytes = File.ReadAllBytes(ToFilePath(unrelatedPath));
            AvatarPresetUploaderWindow window = null;
            Func<AvatarPresetSettings> previousFactory = AvatarPresetUploaderWindow.SettingsFactoryOverrideForTests;
            string previousPath = AvatarPresetUploaderWindow.SettingsPathOverrideForTests;
            bool delayCallObserved = false;
            EditorApplication.CallbackFunction observeDelayCall = () => delayCallObserved = true;
            try
            {
                AvatarPresetUploaderWindow.SettingsPathOverrideForTests = null;
                AvatarPresetUploaderWindow.SettingsFactoryOverrideForTests = () => settings;
                window = ScriptableObject.CreateInstance<AvatarPresetUploaderWindow>();
                ShowWindow(window);
                settings.search = "target-saved-by-delay";
                EditorUtility.SetDirty(settings);
                unrelated.search = "unrelated-unsaved-by-delay";
                EditorUtility.SetDirty(unrelated);

                window.SavePopupEdit("Schedule test settings save");
                EditorApplication.delayCall += observeDelayCall;
                yield return WaitForDelayCall(() => delayCallObserved);

                AssertSettingsWasSaved(settings, "target-saved-by-delay");
                AssertUnrelatedAssetWasNotSaved(unrelated, unrelatedPath, unrelatedBytes);
            }
            finally
            {
                EditorApplication.delayCall -= observeDelayCall;
                Cleanup(window, null, unrelated, folder, createdSettingsRoot, previousFactory, previousPath);
            }
        }

        [Test]
        public void ClosingWindowSavesOnlyPersistentWindowSettings()
        {
            bool createdSettingsRoot;
            string folder = CreateTestFolder(out createdSettingsRoot);
            string settingsPath = folder + "/WindowSettings.asset";
            string unrelatedPath = folder + "/UnrelatedSettings.asset";
            AvatarPresetSettings settings = CreatePersistentSettings(settingsPath, "target-before-close");
            AvatarPresetSettings unrelated = CreatePersistentSettings(unrelatedPath, "unrelated-before-close");
            byte[] unrelatedBytes = File.ReadAllBytes(ToFilePath(unrelatedPath));
            AvatarPresetUploaderWindow window = null;
            Func<AvatarPresetSettings> previousFactory = AvatarPresetUploaderWindow.SettingsFactoryOverrideForTests;
            string previousPath = AvatarPresetUploaderWindow.SettingsPathOverrideForTests;
            try
            {
                AvatarPresetUploaderWindow.SettingsPathOverrideForTests = null;
                AvatarPresetUploaderWindow.SettingsFactoryOverrideForTests = () => settings;
                window = ScriptableObject.CreateInstance<AvatarPresetUploaderWindow>();
                ShowWindow(window);
                settings.search = "target-saved-by-close";
                EditorUtility.SetDirty(settings);
                unrelated.search = "unrelated-unsaved-by-close";
                EditorUtility.SetDirty(unrelated);

                window.SavePopupEdit("Schedule save before close");
                window.Close();
                UnityEngine.Object.DestroyImmediate(window);
                window = null;

                AssertSettingsWasSaved(settings, "target-saved-by-close");
                AssertUnrelatedAssetWasNotSaved(unrelated, unrelatedPath, unrelatedBytes);
            }
            finally
            {
                Cleanup(window, null, unrelated, folder, createdSettingsRoot, previousFactory, previousPath);
            }
        }

        [UnityTest]
        public IEnumerator TransientSettingsNeverSaveUnrelatedPersistentAssets()
        {
            bool createdSettingsRoot;
            string folder = CreateTestFolder(out createdSettingsRoot);
            string unrelatedPath = folder + "/UnrelatedSettings.asset";
            AvatarPresetSettings unrelated = CreatePersistentSettings(unrelatedPath, "unrelated-before-transient");
            byte[] unrelatedBytes = File.ReadAllBytes(ToFilePath(unrelatedPath));
            AvatarPresetSettings transient = ScriptableObject.CreateInstance<AvatarPresetSettings>();
            AvatarPresetUploaderWindow window = null;
            Func<AvatarPresetSettings> previousFactory = AvatarPresetUploaderWindow.SettingsFactoryOverrideForTests;
            string previousPath = AvatarPresetUploaderWindow.SettingsPathOverrideForTests;
            bool delayCallObserved = false;
            EditorApplication.CallbackFunction observeDelayCall = () => delayCallObserved = true;
            try
            {
                AvatarPresetUploaderWindow.SettingsPathOverrideForTests = null;
                AvatarPresetUploaderWindow.SettingsFactoryOverrideForTests = () => transient;
                window = ScriptableObject.CreateInstance<AvatarPresetUploaderWindow>();
                ShowWindow(window);
                transient.search = "transient-settings";
                EditorUtility.SetDirty(transient);
                unrelated.search = "unrelated-unsaved-by-transient";
                EditorUtility.SetDirty(unrelated);

                window.SavePopupEdit("Schedule transient settings save");
                EditorApplication.delayCall += observeDelayCall;
                yield return WaitForDelayCall(() => delayCallObserved);
                AssertUnrelatedAssetWasNotSaved(unrelated, unrelatedPath, unrelatedBytes);

                transient.search = "transient-settings-before-close";
                window.SavePopupEdit("Schedule transient save before close");
                window.Close();
                UnityEngine.Object.DestroyImmediate(window);
                window = null;
                AssertUnrelatedAssetWasNotSaved(unrelated, unrelatedPath, unrelatedBytes);
            }
            finally
            {
                EditorApplication.delayCall -= observeDelayCall;
                Cleanup(window, transient, unrelated, folder, createdSettingsRoot, previousFactory, previousPath);
            }
        }

        static string CreateTestFolder(out bool createdSettingsRoot)
        {
            createdSettingsRoot = !AssetDatabase.IsValidFolder(SettingsRoot);
            if (createdSettingsRoot) AssetDatabase.CreateFolder("Assets", "AvatarPresetUploader");
            string folder = SettingsRoot + "/SaveTests-" + Guid.NewGuid().ToString("N");
            AssetDatabase.CreateFolder(SettingsRoot, Path.GetFileName(folder));
            Assert.That(AssetDatabase.IsValidFolder(folder), Is.True);
            return folder;
        }

        static AvatarPresetSettings CreatePersistentSettings(string assetPath, string search)
        {
            var settings = ScriptableObject.CreateInstance<AvatarPresetSettings>();
            settings.search = search;
            AssetDatabase.CreateAsset(settings, assetPath);
            AssetDatabase.SaveAssetIfDirty(settings);
            return settings;
        }

        static void ShowWindow(AvatarPresetUploaderWindow window)
        {
            typeof(AvatarPresetUploaderWindow).GetField("tab",
                System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(window, 2);
            window.ShowUtility();
        }

        static IEnumerator WaitForDelayCall(Func<bool> completed)
        {
            for (int frame = 0; frame < 120 && !completed(); frame++) yield return null;
            Assert.That(completed(), Is.True, "The registered EditorApplication.delayCall completed.");
        }

        static void AssertSettingsWasSaved(AvatarPresetSettings settings, string marker)
        {
            Assert.That(EditorUtility.IsPersistent(settings), Is.True);
            Assert.That(EditorUtility.IsDirty(settings), Is.False, "The target settings asset is clean after its save callback.");
            Assert.That(File.ReadAllText(ToFilePath(AssetDatabase.GetAssetPath(settings))), Does.Contain(marker),
                "The target settings marker is present in the saved asset bytes.");
        }

        static void AssertUnrelatedAssetWasNotSaved(AvatarPresetSettings unrelated, string assetPath, byte[] originalBytes)
        {
            Assert.That(EditorUtility.IsDirty(unrelated), Is.True, "The unrelated asset remains dirty.");
            CollectionAssert.AreEqual(originalBytes, File.ReadAllBytes(ToFilePath(assetPath)),
                "The unrelated persistent asset bytes are unchanged on disk.");
        }

        static string ToFilePath(string assetPath)
        {
            string project = Directory.GetParent(Application.dataPath).FullName;
            return Path.GetFullPath(Path.Combine(project, assetPath.Replace('/', Path.DirectorySeparatorChar)));
        }

        static void Cleanup(AvatarPresetUploaderWindow window, AvatarPresetSettings transient,
            AvatarPresetSettings unrelated, string folder, bool createdSettingsRoot,
            Func<AvatarPresetSettings> previousFactory, string previousPath)
        {
            if (unrelated && EditorUtility.IsPersistent(unrelated)) EditorUtility.ClearDirty(unrelated);
            if (window)
            {
                window.Close();
                UnityEngine.Object.DestroyImmediate(window);
            }
            AvatarPresetUploaderWindow.SettingsFactoryOverrideForTests = previousFactory;
            AvatarPresetUploaderWindow.SettingsPathOverrideForTests = previousPath;
            if (transient) UnityEngine.Object.DestroyImmediate(transient);
            if (AssetDatabase.IsValidFolder(folder)) AssetDatabase.DeleteAsset(folder);
            if (createdSettingsRoot && AssetDatabase.IsValidFolder(SettingsRoot) &&
                Directory.Exists(ToFilePath(SettingsRoot)) && Directory.GetFileSystemEntries(ToFilePath(SettingsRoot)).Length == 0)
                AssetDatabase.DeleteAsset(SettingsRoot);
        }
    }
}
