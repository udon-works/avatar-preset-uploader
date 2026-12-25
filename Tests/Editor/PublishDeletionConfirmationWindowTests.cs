using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace UdonWorks.AvatarPresetUploader.Tests
{
    public sealed class PublishDeletionConfirmationWindowTests
    {
        const string UploadCombinationId = "comb-option-upload";
        const string UploadBlueprintId = "bp-upload";
        const string DeletionCombinationId = "comb-option-delete";
        const string DeletionBlueprintId = "bp-delete";

        [UnityTest, Explicit("Requires interactive Unity Editor GUI input.")]
        public IEnumerator SynchronizeConfirmationCancelKeepsSnapshotAndSelection()
        {
            yield return RunConfirmationCase(false, false);
        }

        [UnityTest, Explicit("Requires interactive Unity Editor GUI input.")]
        public IEnumerator SynchronizeConfirmationConfirmQueuesCapturedIdentitiesOnce()
        {
            yield return RunConfirmationCase(true, false);
        }

        [UnityTest, Explicit("Requires interactive Unity Editor GUI input.")]
        public IEnumerator ClosingSynchronizeConfirmationCancelsWithoutQueueing()
        {
            yield return RunConfirmationCase(false, true);
        }

        static IEnumerator RunConfirmationCase(bool confirm, bool closeWindow)
        {
            AvatarPresetSettings settings = CreateSettings();
            AvatarPresetUploaderWindow window = null;
            PublishDeletionConfirmationWindow dialog = null;
            var layoutErrors = new List<string>();
            Application.LogCallback onLog = (condition, stackTrace, type) =>
            {
                if (condition.IndexOf("EndLayoutGroup", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    condition.IndexOf("BeginLayoutGroup", StringComparison.OrdinalIgnoreCase) >= 0)
                    layoutErrors.Add(condition + "\n" + stackTrace);
            };
            AvatarPresetUploaderWindow.SettingsFactoryOverrideForTests = () => settings;
            Application.logMessageReceived += onLog;
            try
            {
                window = ScriptableObject.CreateInstance<AvatarPresetUploaderWindow>();
                typeof(AvatarPresetUploaderWindow).GetField("tab", BindingFlags.Instance | BindingFlags.NonPublic)
                    .SetValue(window, 2);
                window.position = new Rect(100f, 100f, 760f, 560f);
                window.ShowUtility();
                window.Focus();
                yield return Render(window);

                Assert.That(window.PublishSynchronizeRectForTests.width, Is.GreaterThan(0f));
                ClickTwice(window, window.PublishSynchronizeRectForTests);
                yield return null;
                AssertNoRunSnapshot(settings);

                for (int attempt = 0; attempt < 8 && dialog == null; attempt++)
                {
                    yield return null;
                    dialog = Resources.FindObjectsOfTypeAll<PublishDeletionConfirmationWindow>()
                        .FirstOrDefault(candidate => candidate != null);
                }
                Assert.That(dialog, Is.Not.Null, "Synchronize opens its aggregate confirmation after the parent IMGUI event returns.");
                Assert.That(Resources.FindObjectsOfTypeAll<PublishDeletionConfirmationWindow>().Count(candidate => candidate != null),
                    Is.EqualTo(1), "Only one confirmation window may be outstanding.");
                Assert.That(ReadField<int>(dialog, "uploadCount"), Is.EqualTo(1));
                Assert.That(ReadField<List<string>>(dialog, "deletionNames"), Is.EqualTo(new[] { "Delete avatar — Disabled" }));
                yield return Render(dialog);
                Assert.That(layoutErrors, Is.Empty, string.Join("\n", layoutErrors));

                if (closeWindow)
                {
                    dialog.Close();
                }
                else
                {
                    Rect button = confirm ? dialog.ConfirmButtonRectForTests : dialog.CancelButtonRectForTests;
                    yield return Click(dialog, button);
                }
                yield return null;
                yield return null;
                Assert.That(layoutErrors, Is.Empty, string.Join("\n", layoutErrors));

                Assert.That(settings.FindPlatform(UploadCombinationId, UploadPlatform.Windows).selected, Is.True);
                Assert.That(settings.FindDeletion(DeletionCombinationId, DeletionBlueprintId).selected, Is.True);
                if (confirm)
                {
                    Assert.That(settings.showRunResults, Is.True);
                    Assert.That(settings.runPlatformKeys, Is.EqualTo(new[]
                        { DemoPipeline.RunPlatformKey(settings.FindPlatform(UploadCombinationId, UploadPlatform.Windows)) }));
                    Assert.That(settings.runDeletionKeys, Is.EqualTo(new[]
                        { AvatarPresetSettings.DeletionKey(DeletionCombinationId, DeletionBlueprintId) }));
                    Assert.That(settings.runRowKeys, Does.Contain(PublishMatrixProjection.UploadRowKey(UploadCombinationId, UploadBlueprintId)));
                    Assert.That(settings.runRowKeys, Does.Contain(PublishMatrixProjection.DeletionRowKey(DeletionCombinationId, DeletionBlueprintId)));
                    Assert.That(settings.platforms.Count(record => record.build == OperationStatus.Queued) +
                        settings.platforms.Count(record => record.upload == OperationStatus.Queued), Is.EqualTo(1));
                    Assert.That(settings.deletions.Count(record => record.status == DeletionStatus.Queued), Is.EqualTo(1));
                }
                else
                {
                    AssertNoRunSnapshot(settings);
                }
            }
            finally
            {
                Application.logMessageReceived -= onLog;
                AvatarPresetUploaderWindow.SettingsFactoryOverrideForTests = null;
                if (dialog != null) dialog.Close();
                if (window != null)
                {
                    window.Close();
                    UnityEngine.Object.DestroyImmediate(window);
                }
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        static AvatarPresetSettings CreateSettings()
        {
            var settings = ScriptableObject.CreateInstance<AvatarPresetSettings>();
            settings.groups.Add(new FeatureGroup
            {
                id = "confirm-group",
                name = "Confirm group",
                mode = GroupMode.ChooseOne,
                options = new List<PresetOption>
                {
                    new PresetOption { id = "option-upload", name = "Upload avatar" },
                    new PresetOption { id = "option-delete", name = "Delete avatar" }
                }
            });
            settings.combinations.Add(new CombinationRecord
            {
                id = UploadCombinationId,
                optionIds = new List<string> { "option-upload" },
                blueprintId = UploadBlueprintId,
                nameOverride = "Upload avatar",
                wasPresent = true,
                decision = CombinationDecision.Enabled
            });
            settings.EnsurePlatformRecords(UploadCombinationId);
            foreach (var platform in AvatarPresetSettings.AllPlatforms)
                settings.FindPlatform(UploadCombinationId, platform).selected = platform == UploadPlatform.Windows;

            settings.combinations.Add(new CombinationRecord
            {
                id = DeletionCombinationId,
                optionIds = new List<string> { "option-delete" },
                blueprintId = DeletionBlueprintId,
                nameOverride = "Delete avatar",
                wasPresent = true,
                decision = CombinationDecision.Disabled
            });
            settings.EnsurePlatformRecords(DeletionCombinationId);
            foreach (var platform in AvatarPresetSettings.AllPlatforms)
                settings.FindPlatform(DeletionCombinationId, platform).upload = OperationStatus.Uploaded;
            settings.EnsureDeletionRecord(DeletionCombinationId, DeletionBlueprintId, "Delete avatar", DeletionReason.Disabled).selected = true;
            return settings;
        }

        static void AssertNoRunSnapshot(AvatarPresetSettings settings)
        {
            Assert.That(settings.showRunResults, Is.False);
            Assert.That(settings.runPlatformKeys, Is.Empty);
            Assert.That(settings.runDeletionKeys, Is.Empty);
            Assert.That(settings.runRowKeys, Is.Empty);
            Assert.That(settings.platforms.Any(record => record.build == OperationStatus.Queued ||
                record.upload == OperationStatus.Queued), Is.False);
            Assert.That(settings.deletions.Any(record => record.status == DeletionStatus.Queued), Is.False);
        }

        static T ReadField<T>(object target, string name)
        {
            return (T)target.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(target);
        }

        static IEnumerator Render(EditorWindow window)
        {
            window.Repaint();
            yield return null;
            yield return null;
        }

        static IEnumerator Click(EditorWindow window, Rect rect)
        {
            Assert.That(rect.width, Is.GreaterThan(0f), "The requested control must have a real GUI rectangle.");
            Vector2 point = rect.center;
            window.SendEvent(new Event { type = EventType.MouseDown, mousePosition = point, button = 0 });
            yield return null;
            window.SendEvent(new Event { type = EventType.MouseUp, mousePosition = point, button = 0 });
            yield return null;
        }

        static void ClickTwice(EditorWindow window, Rect rect)
        {
            Assert.That(rect.width, Is.GreaterThan(0f), "The requested control must have a real GUI rectangle.");
            Vector2 point = rect.center;
            for (int click = 0; click < 2; click++)
            {
                window.SendEvent(new Event { type = EventType.MouseDown, mousePosition = point, button = 0 });
                window.SendEvent(new Event { type = EventType.MouseUp, mousePosition = point, button = 0 });
            }
        }
    }
}
