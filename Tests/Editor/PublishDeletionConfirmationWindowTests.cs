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

        [Test]
        public void ConfirmationResolutionCancelAndConfirmUseSnapshotExactlyOnce()
        {
            AvatarPresetSettings settings = CreateSettings();
            AvatarPresetUploaderWindow window = null;
            AvatarPresetUploaderWindow.SettingsFactoryOverrideForTests = () => settings;
            try
            {
                window = ScriptableObject.CreateInstance<AvatarPresetUploaderWindow>();
                int lifecycle = ReadField<int>(window, "publishConfirmationLifecycle");
                var uploads = new List<string>
                {
                    DemoPipeline.RunPlatformKey(settings.FindPlatform(UploadCombinationId, UploadPlatform.Windows))
                };
                var deletions = new List<string>
                {
                    AvatarPresetSettings.DeletionKey(DeletionCombinationId, DeletionBlueprintId)
                };
                var rows = new List<string>
                {
                    PublishMatrixProjection.UploadRowKey(UploadCombinationId, UploadBlueprintId),
                    PublishMatrixProjection.DeletionRowKey(DeletionCombinationId, DeletionBlueprintId)
                };

                Assert.That(window.TryBeginPublishDeletionConfirmation(), Is.True);
                Assert.That(window.TryBeginPublishDeletionConfirmation(), Is.False,
                    "A second Synchronize path cannot open another aggregate modal.");
                window.CompletePublishDeletionConfirmation(false, settings, lifecycle, uploads, deletions, rows);
                AssertNoRunSnapshot(settings);
                Assert.That(ReadField<bool>(window, "publishDeletionConfirmationPending"), Is.False);

                Assert.That(window.TryBeginPublishDeletionConfirmation(), Is.True);
                window.CompletePublishDeletionConfirmation(true, settings, lifecycle, uploads, deletions, rows);
                window.CompletePublishDeletionConfirmation(true, settings, lifecycle, uploads, deletions, rows);
                Assert.That(settings.runPlatformKeys, Is.EqualTo(uploads));
                Assert.That(settings.runDeletionKeys, Is.EqualTo(deletions));
                Assert.That(settings.runRowKeys, Is.EqualTo(rows));
                Assert.That(settings.platforms.Count(record => record.build == OperationStatus.Queued) +
                    settings.platforms.Count(record => record.upload == OperationStatus.Queued), Is.EqualTo(1));
                Assert.That(settings.deletions.Count(record => record.status == DeletionStatus.Queued), Is.EqualTo(1));
                Assert.That(ReadField<bool>(window, "publishDeletionConfirmationPending"), Is.False);
            }
            finally
            {
                AvatarPresetUploaderWindow.SettingsFactoryOverrideForTests = null;
                if (window != null)
                    UnityEngine.Object.DestroyImmediate(window);
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        [Test]
        public void ConfirmationResolutionIgnoresStaleOwnerLifecycle()
        {
            AvatarPresetSettings settings = CreateSettings();
            AvatarPresetUploaderWindow window = null;
            AvatarPresetUploaderWindow.SettingsFactoryOverrideForTests = () => settings;
            try
            {
                window = ScriptableObject.CreateInstance<AvatarPresetUploaderWindow>();
                int lifecycle = ReadField<int>(window, "publishConfirmationLifecycle");
                Assert.That(window.TryBeginPublishDeletionConfirmation(), Is.True);
                window.CompletePublishDeletionConfirmation(true, settings, lifecycle + 1,
                    new List<string> { DemoPipeline.RunPlatformKey(settings.FindPlatform(UploadCombinationId, UploadPlatform.Windows)) },
                    new List<string> { AvatarPresetSettings.DeletionKey(DeletionCombinationId, DeletionBlueprintId) },
                    new List<string> { PublishMatrixProjection.UploadRowKey(UploadCombinationId, UploadBlueprintId) });
                AssertNoRunSnapshot(settings);
                Assert.That(ReadField<bool>(window, "publishDeletionConfirmationPending"), Is.True,
                    "A stale callback must not modify state owned by a newer window lifecycle.");
            }
            finally
            {
                AvatarPresetUploaderWindow.SettingsFactoryOverrideForTests = null;
                if (window != null)
                    UnityEngine.Object.DestroyImmediate(window);
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        [UnityTest, Explicit("Run in the Unity GUI and click Cancel in the deletion confirmation.")]
        public IEnumerator SynchronizeConfirmationCancelKeepsSnapshotAndSelection()
        {
            yield return RunConfirmationCase(false);
        }

        [UnityTest, Explicit("Run in the Unity GUI and click Confirm deletions in the modal.")]
        public IEnumerator SynchronizeConfirmationConfirmQueuesCapturedIdentitiesOnce()
        {
            yield return RunConfirmationCase(true);
        }

        [UnityTest, Explicit("Run in the Unity GUI and close the deletion confirmation with its titlebar X.")]
        public IEnumerator ClosingSynchronizeConfirmationCancelsWithoutQueueing()
        {
            yield return RunConfirmationCase(false);
        }

        static IEnumerator RunConfirmationCase(bool confirm)
        {
            AvatarPresetSettings settings = CreateSettings();
            AvatarPresetUploaderWindow window = null;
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
                for (int attempt = 0; attempt < 8 && ReadField<bool>(window, "publishDeletionConfirmationPending"); attempt++)
                    yield return null;
                Assert.That(ReadField<bool>(window, "publishDeletionConfirmationPending"), Is.False,
                    "The requested modal action must return and resolve the captured confirmation.");
                Assert.That(layoutErrors, Is.Empty, string.Join("\n", layoutErrors));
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
            {
                var state = settings.FindPlatform(UploadCombinationId, platform);
                state.selected = platform == UploadPlatform.Windows;
                state.selectionOverridden = true;
            }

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
