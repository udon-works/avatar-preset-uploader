using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using NUnit.Framework;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UdonWorks.AvatarPresetUploader.Tests
{
    public sealed class BuildPublishMatrixTests
    {
        AvatarPresetSettings settings;

        [SetUp]
        public void SetUp()
        {
            settings = ScriptableObject.CreateInstance<AvatarPresetSettings>();
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(settings);
        }

        [Test]
        public void EmptyPublishProjectionContainsNoSelectableOperationRows()
        {
            var rows = PublishMatrixProjection.BuildSelectionRows(settings);

            Assert.That(rows, Is.Empty);
            Assert.That(PublishMatrixProjection.SelectedUploadCount(rows), Is.Zero);
            Assert.That(PublishMatrixProjection.SelectedDeletionCount(rows), Is.Zero);
        }

        [Test]
        public void ProjectionIncludesEnabledUploadsAndDeduplicatesPublishedDeletionRows()
        {
            var enabled = AddCombination("enabled", CombinationDecision.Enabled, true, "bp-enabled", "Enabled avatar");
            AddCombination("disabled", CombinationDecision.Disabled, true, "bp-disabled", "Disabled avatar");
            AddCombination("removed", CombinationDecision.Enabled, false, "bp-removed", "Removed avatar");
            AddCombination("unpublished", CombinationDecision.Disabled, true, "bp-unpublished", "Never published");
            AddCombination("pending", CombinationDecision.Pending, true, "bp-pending", "Pending avatar");
            foreach (var platform in AvatarPresetSettings.AllPlatforms)
                settings.FindPlatform("disabled", platform).upload = OperationStatus.Uploaded;
            settings.FindPlatform("pending", UploadPlatform.Windows).upload = OperationStatus.Uploaded;
            foreach (var platform in AvatarPresetSettings.AllPlatforms)
                settings.obsoleteUploads.Add(new ObsoleteUpload
                {
                    combinationId = "removed",
                    blueprintId = "bp-removed",
                    name = "Removed avatar",
                    platform = platform
                });

            var rows = PublishMatrixProjection.BuildSelectionRows(settings);

            Assert.That(rows.Select(x => x.combinationId), Is.EqualTo(new[] { "enabled", "disabled", "removed" }));
            Assert.That(rows.Count(x => x.isDeletion), Is.EqualTo(2));
            Assert.That(rows.Single(x => x.combinationId == "disabled").deletion.reason, Is.EqualTo(DeletionReason.Disabled));
            Assert.That(rows.Single(x => x.combinationId == "disabled").deletion.selected, Is.True);
            Assert.That(rows.Single(x => x.combinationId == "removed").deletion.reason, Is.EqualTo(DeletionReason.CombinationRemoved));
            Assert.That(rows.Single(x => x.combinationId == "removed").deletion.selected, Is.False);
            Assert.That(settings.deletions.Count(x => x.combinationId == "removed" && x.blueprintId == "bp-removed"), Is.EqualTo(1));
            Assert.That(settings.obsoleteUploads, Is.Empty);
            Assert.That(rows.Any(x => x.combinationId == "pending" || x.combinationId == "unpublished"), Is.False);
            Assert.That(rows.Single(x => x.combinationId == "enabled").platforms, Has.All.Not.Null);
            Assert.That(enabled.blueprintId, Is.EqualTo("bp-enabled"));
            Assert.That(rows.Where(x => x.isDeletion).All(x => x.deletion.status == DeletionStatus.NotStarted), Is.True);
            Assert.That(DemoPipeline.HasWork(settings), Is.False, "Projection and selection never start deletion before synchronization.");
        }

        [Test]
        public void RemovedPendingPublishedCombinationCreatesOneDeletionAndRetainsHistory()
        {
            var combination = AddCombination("removed-pending", CombinationDecision.Pending, false,
                "bp-pending-removed", "Pending avatar history");
            combination.nameOverride = "";
            combination.blueprintHistory.Add("bp-older");
            settings.FindPlatform(combination.id, UploadPlatform.Android).upload = OperationStatus.Uploaded;
            foreach (var platform in AvatarPresetSettings.AllPlatforms)
                settings.obsoleteUploads.Add(new ObsoleteUpload
                {
                    combinationId = combination.id,
                    blueprintId = combination.blueprintId,
                    name = "Pending avatar history",
                    platform = platform
                });

            var rows = PublishMatrixProjection.BuildSelectionRows(settings);

            Assert.That(rows, Has.Count.EqualTo(1));
            Assert.That(rows.Single().isDeletion, Is.True);
            Assert.That(rows.Single().deletion.reason, Is.EqualTo(DeletionReason.CombinationRemoved));
            Assert.That(rows.Single().deletion.blueprintId, Is.EqualTo("bp-pending-removed"));
            Assert.That(rows.Single().deletion.historicalName, Is.EqualTo("Pending avatar history"));
            Assert.That(settings.deletions.Count(x => x.combinationId == combination.id &&
                x.blueprintId == "bp-pending-removed"), Is.EqualTo(1));
            Assert.That(combination.historicalName, Is.EqualTo("Pending avatar history"));
            Assert.That(combination.blueprintHistory, Does.Contain("bp-older"));
            Assert.That(settings.obsoleteUploads, Is.Empty);

            PublishMatrixProjection.SetRowSelection(rows.Single(), true, false);
            DemoPipeline.QueueDeletion(settings,
                new[] { AvatarPresetSettings.DeletionKey(combination.id, "bp-pending-removed") });
            Assert.That(rows.Single().deletion.status, Is.EqualTo(DeletionStatus.Queued));
        }

        [Test]
        public void EnabledLegacyObsoleteBlueprintMovesToHistoryWithoutCreatingDeletion()
        {
            var combination = AddCombination("reenabled", CombinationDecision.Enabled, true, "bp-current", "Re-enabled avatar");
            foreach (var platform in AvatarPresetSettings.AllPlatforms)
                settings.obsoleteUploads.Add(new ObsoleteUpload
                {
                    combinationId = combination.id,
                    blueprintId = "bp-previous",
                    name = "Previous avatar",
                    platform = platform
                });

            var rows = PublishMatrixProjection.BuildSelectionRows(settings);

            Assert.That(rows, Has.Count.EqualTo(1));
            Assert.That(rows.Single().isDeletion, Is.False);
            Assert.That(combination.blueprintId, Is.EqualTo("bp-current"));
            Assert.That(combination.blueprintHistory, Does.Contain("bp-previous"));
            Assert.That(settings.obsoleteUploads, Is.Empty);
            Assert.That(settings.deletions, Is.Empty);
        }

        [Test]
        public void DefaultsAndResetSeparateFreshnessFromExecutionAndRestoreDeletionRecommendations()
        {
            settings.groups.Add(new FeatureGroup
            {
                mode = GroupMode.MultipleAllowed,
                options = new List<PresetOption>
                {
                    new PresetOption { id = "option-a", name = "A" },
                    new PresetOption { id = "option-b", name = "B" }
                }
            });
            CombinationEngine.Reconcile(settings);
            var freshCombination = settings.FindCombination(CombinationEngine.CanonicalId(new[] { "option-a" }));
            var failedCombination = settings.FindCombination(CombinationEngine.CanonicalId(new[] { "option-b" }));
            freshCombination.decision = CombinationDecision.Enabled;
            failedCombination.decision = CombinationDecision.Enabled;
            var newState = settings.FindPlatform(freshCombination.id, UploadPlatform.Windows);
            var changed = settings.FindPlatform(freshCombination.id, UploadPlatform.Android);
            var latest = settings.FindPlatform(freshCombination.id, UploadPlatform.IOS);
            var failedLatest = settings.FindPlatform(failedCombination.id, UploadPlatform.Windows);
            var unknown = settings.FindPlatform(failedCombination.id, UploadPlatform.Android);
            changed.freshness = DemoFreshness.Changed;
            unknown.freshness = DemoFreshness.Unknown;
            latest.freshness = DemoFreshness.Latest;
            failedLatest.freshness = DemoFreshness.Latest;
            CombinationEngine.Reconcile(settings);
            Assert.That(newState.freshness, Is.EqualTo(DemoFreshness.New));
            Assert.That(newState.selected, Is.True, "New is selected by default.");
            Assert.That(latest.selected, Is.False, "Latest is unselected by default.");
            Assert.That(failedLatest.selected, Is.False, "A second Latest target is also unselected by default.");
            Assert.That(changed.selected, Is.True, "Changed is selected by default.");
            Assert.That(unknown.selected, Is.True, "Unknown is selected by default.");
            latest.selected = true;
            changed.selected = false;
            unknown.selected = false;
            failedLatest.upload = OperationStatus.UploadFailed;
            failedLatest.selected = false;
            foreach (var state in settings.platforms) state.selectionOverridden = true;
            var disabled = settings.EnsureDeletionRecord("disabled", "bp-disabled", "Disabled", DeletionReason.Disabled);
            var removed = settings.EnsureDeletionRecord("removed", "bp-old", "Removed", DeletionReason.CombinationRemoved);
            disabled.selected = false;
            removed.selected = true;

            PublishMatrixProjection.ResetRecommendations(settings);

            Assert.That(latest.selected, Is.False);
            Assert.That(failedLatest.selected, Is.True, "Reset keeps failed Latest work selected for retry, preserving existing recommendations.");
            Assert.That(changed.selected, Is.True);
            Assert.That(unknown.selected, Is.True);
            Assert.That(latest.selectionOverridden, Is.False);
            Assert.That(disabled.selected, Is.True);
            Assert.That(removed.selected, Is.False);
        }

        [Test]
        public void RowColumnAndWholeTableSelectionKeepTheirScopesAndTriState()
        {
            AddCombination("one", CombinationDecision.Enabled, true, "bp-one", "One");
            AddCombination("two", CombinationDecision.Enabled, true, "bp-two", "Two");
            var first = settings.FindPlatform("one", UploadPlatform.Windows);
            first.freshness = DemoFreshness.Latest;
            first.selected = false;
            var rows = PublishMatrixProjection.BuildSelectionRows(settings);
            var row = rows.Single(x => x.combinationId == "one");
            var mixed = PublishMatrixProjection.Aggregate(new[] { true, false, true });
            Assert.That(mixed.all, Is.False);
            Assert.That(mixed.any, Is.True);
            Assert.That(mixed.mixed, Is.True);
            var wholeTable = PublishMatrixProjection.AggregateWholeTable(rows);
            Assert.That(wholeTable.all, Is.False);
            Assert.That(wholeTable.any, Is.True);
            Assert.That(wholeTable.mixed, Is.True, "A partially selected upload row must render the whole-table checkbox as mixed.");

            PublishMatrixProjection.SetRowSelection(row, true, true);
            Assert.That(row.platforms.Single(x => x.platform == UploadPlatform.Windows).selected, Is.False);
            Assert.That(row.platforms.Where(x => x.platform != UploadPlatform.Windows).All(x => x.selected), Is.True);

            var deletion = settings.EnsureDeletionRecord("old", "bp-old", "Old", DeletionReason.CombinationRemoved);
            var deletionRow = new PublishMatrixRow
            {
                key = PublishMatrixProjection.DeletionRowKey("old", "bp-old"),
                combinationId = "old",
                blueprintId = "bp-old",
                deletion = deletion,
                platforms = AvatarPresetSettings.AllPlatforms.Select(_ => (PlatformRecord)null).ToArray()
            };
            rows.Add(deletionRow);
            PublishMatrixProjection.SetColumnSelection(rows, UploadPlatform.Android, true, false);
            Assert.That(settings.FindPlatform("one", UploadPlatform.Android).selected, Is.True);
            Assert.That(settings.FindPlatform("two", UploadPlatform.Android).selected, Is.True);
            Assert.That(deletion.selected, Is.False, "Platform columns never select avatar deletions.");
            var wholeTablePlan = PublishMatrixProjection.CreateWholeSelectionPlan(rows, true);
            Assert.That(wholeTablePlan.Apply(false, false, false), Is.False);
            Assert.That(deletion.selected, Is.False, "Unconfirmed deletion candidates remain unchanged.");
            Assert.That(wholeTablePlan.Apply(true, false, false), Is.True);
            Assert.That(deletion.selected, Is.True);
            var clearPlan = PublishMatrixProjection.CreateWholeSelectionPlan(rows, false);
            Assert.That(clearPlan.Apply(true, false, false), Is.True);
            Assert.That(rows.Where(x => !x.isDeletion).SelectMany(x => x.platforms).All(x => x == null || !x.selected), Is.True);
            Assert.That(deletion.selected, Is.False);
        }

        [Test]
        public void WholeTableConfirmationCancelKeepsEverySelectionAndLatestChoiceIsAppliedOnce()
        {
            AddCombination("enabled", CombinationDecision.Enabled, true, "bp-enabled", "Enabled");
            var latest = settings.FindPlatform("enabled", UploadPlatform.Windows);
            latest.freshness = DemoFreshness.Latest;
            latest.selected = false;
            var android = settings.FindPlatform("enabled", UploadPlatform.Android);
            android.selected = false;
            android.selectionOverridden = true;
            var removed = settings.EnsureDeletionRecord("removed", "bp-removed", "Removed", DeletionReason.CombinationRemoved);
            var rows = PublishMatrixProjection.BuildSelectionRows(settings);
            var plan = PublishMatrixProjection.CreateWholeSelectionPlan(rows, true);
            Assert.That(plan.NewlySelectedDeletionCount, Is.EqualTo(1));
            Assert.That(plan.NewlySelectedRemovedCount, Is.EqualTo(1));
            Assert.That(plan.NewlySelectedLatestCount, Is.EqualTo(1));

            Assert.That(plan.Apply(false, false, false), Is.False, "Canceling deletion confirmation applies nothing.");
            Assert.That(latest.selected, Is.False);
            Assert.That(android.selected, Is.False);
            Assert.That(removed.selected, Is.False);
            Assert.That(plan.Apply(true, true, false), Is.False, "Canceling the aggregate Latest warning applies nothing.");
            Assert.That(latest.selected, Is.False);
            Assert.That(android.selected, Is.False);
            Assert.That(removed.selected, Is.False);

            Assert.That(plan.Apply(true, false, true), Is.True);
            Assert.That(latest.selected, Is.False, "Select non-latest only preserves the Latest target as unselected.");
            Assert.That(android.selected, Is.True);
            Assert.That(removed.selected, Is.True);
        }

        [Test]
        public void ZeroSelectionAndRunCountsUseSelectedOperationSnapshot()
        {
            var combination = AddCombination("avatar", CombinationDecision.Enabled, true, "bp-avatar", "Avatar");
            foreach (var state in settings.platforms)
            {
                state.selected = false;
                state.selectionOverridden = true;
            }
            var selectionRows = PublishMatrixProjection.BuildSelectionRows(settings);
            Assert.That(PublishMatrixProjection.SelectedUploadCount(selectionRows) +
                PublishMatrixProjection.SelectedDeletionCount(selectionRows), Is.Zero);

            var windows = settings.FindPlatform(combination.id, UploadPlatform.Windows);
            var android = settings.FindPlatform(combination.id, UploadPlatform.Android);
            var ios = settings.FindPlatform(combination.id, UploadPlatform.IOS);
            windows.upload = OperationStatus.Uploaded;
            android.upload = OperationStatus.UploadFailed;
            ios.build = OperationStatus.Building;
            settings.runPlatformKeys.AddRange(new[] { windows, android, ios }.Select(DemoPipeline.RunPlatformKey));
            var queued = settings.EnsureDeletionRecord("queued", "bp-queued", "Queued", DeletionReason.Disabled);
            queued.status = DeletionStatus.Queued;
            var canceled = settings.EnsureDeletionRecord("canceled", "bp-canceled", "Canceled", DeletionReason.CombinationRemoved);
            canceled.status = DeletionStatus.Canceled;
            settings.runDeletionKeys.AddRange(new[]
            {
                AvatarPresetSettings.DeletionKey(queued.combinationId, queued.blueprintId),
                AvatarPresetSettings.DeletionKey(canceled.combinationId, canceled.blueprintId)
            });

            var summary = PublishMatrixProjection.GetRunSummary(settings);

            Assert.That(summary.total, Is.EqualTo(5));
            Assert.That(summary.processed, Is.EqualTo(3));
            Assert.That(summary.succeeded, Is.EqualTo(1));
            Assert.That(summary.failed, Is.EqualTo(1));
            Assert.That(summary.canceled, Is.EqualTo(1));
            Assert.That(summary.running, Is.EqualTo(1));
            Assert.That(summary.queued, Is.EqualTo(1));
        }

        [Test]
        public void PublishProgressAndRetryLabelsDescribeTheCurrentRunStateAndScope()
        {
            var complete = new PublishRunSummary { total = 3, processed = 3, succeeded = 3 };
            var partial = new PublishRunSummary { total = 3, processed = 3, succeeded = 1, failed = 1, canceled = 1 };
            var canceled = new PublishRunSummary { total = 2, processed = 2, canceled = 2 };

            Assert.That(AvatarPresetUploaderWindow.PublishRunState(complete, false, false), Is.EqualTo("Complete"));
            Assert.That(AvatarPresetUploaderWindow.PublishRunState(partial, false, false), Is.EqualTo("Partial"));
            Assert.That(AvatarPresetUploaderWindow.PublishRunState(canceled, false, false), Is.EqualTo("Canceled"));
            Assert.That(AvatarPresetUploaderWindow.PublishRunState(complete, true, false), Is.EqualTo("Running"));
            Assert.That(AvatarPresetUploaderWindow.PublishRunState(partial, true, true), Is.EqualTo("Paused"));
            Assert.That(AvatarPresetUploaderWindow.RetryPublishLabel(2, 2), Is.EqualTo("Retry failed (2)"));
            Assert.That(AvatarPresetUploaderWindow.RetryPublishLabel(0, 3), Is.EqualTo("Retry unfinished (3)"));
            Assert.That(AvatarPresetUploaderWindow.RetryPublishLabel(1, 3), Is.EqualTo("Retry failed / unfinished (3)"));
        }

        [Test]
        public void RunParticipationIsTrackedPerPlatformAndDeletionErrorIdentityIncludesBlueprint()
        {
            var combination = AddCombination("avatar", CombinationDecision.Enabled, true, "bp-current", "Avatar");
            var windows = settings.FindPlatform(combination.id, UploadPlatform.Windows);
            var android = settings.FindPlatform(combination.id, UploadPlatform.Android);
            windows.upload = OperationStatus.Uploading;
            android.upload = OperationStatus.Uploaded;
            settings.runPlatformKeys.Add(DemoPipeline.RunPlatformKey(windows));

            Assert.That(PublishMatrixProjection.IsPlatformParticipant(settings, windows), Is.True);
            Assert.That(PublishMatrixProjection.IsPlatformParticipant(settings, android), Is.False);
            Assert.That(PublishMatrixProjection.IsPlatformParticipant(settings, null), Is.False);
            Assert.That(PublishMatrixProjection.SameErrorIdentity(true, "avatar", UploadPlatform.Windows, "bp-current",
                true, "avatar", UploadPlatform.IOS, "bp-current"), Is.True,
                "Avatar-wide deletion navigation is keyed by combination and Blueprint identity.");
            Assert.That(PublishMatrixProjection.SameErrorIdentity(true, "avatar", UploadPlatform.Windows, "bp-old",
                true, "avatar", UploadPlatform.IOS, "bp-current"), Is.False);
            Assert.That(PublishMatrixProjection.SameErrorIdentity(false, "avatar", UploadPlatform.Windows, "bp-current",
                false, "avatar", UploadPlatform.Android, "bp-current"), Is.False);
        }

        [Test]
        public void SuccessfulDeletionClearsActivePublicationAndKeepsBlueprintHistoryForNewUpload()
        {
            var combination = AddCombination("avatar", CombinationDecision.Disabled, true, "bp-original", "Historical avatar");
            foreach (var platform in AvatarPresetSettings.AllPlatforms)
                settings.FindPlatform(combination.id, platform).upload = OperationStatus.Uploaded;
            var deletion = settings.EnsureDeletionRecord(combination.id, combination.blueprintId, "Historical avatar", DeletionReason.Disabled);
            string key = AvatarPresetSettings.DeletionKey(combination.id, combination.blueprintId);
            DemoPipeline.QueueDeletion(settings, new[] { key });
            RunToCompletion(settings, 4);

            Assert.That(deletion.status, Is.EqualTo(DeletionStatus.Deleted));
            Assert.That(combination.blueprintId, Is.Empty);
            Assert.That(combination.blueprintHistory, Does.Contain("bp-original"));
            foreach (var state in settings.platforms.Where(x => x.combinationId == combination.id))
            {
                Assert.That(state.upload, Is.EqualTo(OperationStatus.NotStarted));
                Assert.That(state.freshness, Is.EqualTo(DemoFreshness.New));
                Assert.That(state.selected, Is.False);
            }

            combination.decision = CombinationDecision.Enabled;
            CombinationEngine.SyncDeletionRecords(settings);
            Assert.That(combination.blueprintId, Is.Not.Empty);
            Assert.That(combination.blueprintId, Is.Not.EqualTo("bp-original"));
            Assert.That(settings.platforms.Where(x => x.combinationId == combination.id).All(x => x.selected), Is.True);
            Assert.That(PublishMatrixProjection.BuildSelectionRows(settings).Any(x => x.deletion == deletion), Is.False);
        }

        [Test]
        public void DeletingHistoricalBlueprintPreservesDifferentActivePublicationAcrossPlatforms()
        {
            var combination = AddCombination("avatar", CombinationDecision.Disabled, true, "bp-current", "Avatar");
            foreach (var platform in AvatarPresetSettings.AllPlatforms)
            {
                var state = settings.FindPlatform(combination.id, platform);
                state.build = OperationStatus.Built;
                state.upload = OperationStatus.Uploaded;
                state.freshness = DemoFreshness.Latest;
                state.selected = false;
            }
            combination.blueprintHistory.Add("bp-historical");
            var deletion = settings.EnsureDeletionRecord(combination.id, "bp-historical", "Avatar", DeletionReason.Disabled);

            DemoPipeline.QueueDeletion(settings,
                new[] { AvatarPresetSettings.DeletionKey(combination.id, "bp-historical") });
            RunToCompletion(settings, 4);

            Assert.That(deletion.status, Is.EqualTo(DeletionStatus.Deleted));
            Assert.That(combination.blueprintId, Is.EqualTo("bp-current"));
            Assert.That(combination.blueprintHistory.Count(x => x == "bp-historical"), Is.EqualTo(1));
            foreach (var state in settings.platforms.Where(x => x.combinationId == combination.id))
            {
                Assert.That(state.upload, Is.EqualTo(OperationStatus.Uploaded));
                Assert.That(state.freshness, Is.EqualTo(DemoFreshness.Latest));
                Assert.That(state.selected, Is.False);
            }
        }

        [Test]
        public void RunSnapshotKeepsDeletedRowsUntilBackToSelectionAndDoesNotExpandRetryScope()
        {
            var enabled = AddCombination("upload", CombinationDecision.Enabled, true, "bp-upload", "Upload");
            var disabled = AddCombination("delete", CombinationDecision.Disabled, true, "bp-delete", "Delete");
            var extra = AddCombination("extra", CombinationDecision.Disabled, true, "bp-extra", "Extra");
            foreach (var platform in AvatarPresetSettings.AllPlatforms)
                settings.FindPlatform(disabled.id, platform).upload = OperationStatus.Uploaded;
            foreach (var platform in AvatarPresetSettings.AllPlatforms)
                settings.FindPlatform(extra.id, platform).upload = OperationStatus.Uploaded;
            settings.FindPlatform(enabled.id, UploadPlatform.Android).selected = false;
            settings.FindPlatform(enabled.id, UploadPlatform.IOS).selected = false;
            var deletion = settings.EnsureDeletionRecord(disabled.id, disabled.blueprintId, "Delete", DeletionReason.Disabled);
            var unconfirmed = settings.EnsureDeletionRecord(extra.id, extra.blueprintId, "Extra", DeletionReason.Disabled);
            unconfirmed.selected = true;
            settings.runPlatformKeys.Add(DemoPipeline.RunPlatformKey(settings.FindPlatform(enabled.id, UploadPlatform.Windows)));
            settings.runDeletionKeys.Add(AvatarPresetSettings.DeletionKey(disabled.id, disabled.blueprintId));
            settings.runRowKeys.AddRange(PublishMatrixProjection.BuildSelectionRows(settings).Select(x => x.key));
            DemoPipeline.Queue(settings, enabled, false, false,
                new HashSet<string>(settings.runPlatformKeys, StringComparer.Ordinal));
            DemoPipeline.QueueDeletion(settings, settings.runDeletionKeys);
            RunToCompletion(settings, 4);

            var results = PublishMatrixProjection.BuildRunRows(settings);
            Assert.That(results.Select(x => x.key), Is.EqualTo(settings.runRowKeys));
            Assert.That(results.Single(x => x.isDeletion && x.deletion == deletion).deletion.status, Is.EqualTo(DeletionStatus.Deleted));
            Assert.That(unconfirmed.status, Is.EqualTo(DeletionStatus.NotStarted));
            Assert.That(PublishMatrixProjection.BuildSelectionRows(settings).Any(x => x.deletion == deletion), Is.False);
            Assert.That(PublishMatrixProjection.RetryableCount(settings), Is.Zero);
        }

        [Test]
        public void RunRowsRecoverFromExistingPlatformSnapshotWhenRowSnapshotIsMissing()
        {
            var combination = AddCombination("recovered", CombinationDecision.Enabled, true, "bp-recovered", "Recovered");
            settings.runPlatformKeys.Add(DemoPipeline.RunPlatformKey(settings.FindPlatform(combination.id, UploadPlatform.Android)));
            settings.runPlatformKeys.Add(DemoPipeline.RunPlatformKey(settings.FindPlatform(combination.id, UploadPlatform.IOS)));

            var rows = PublishMatrixProjection.BuildRunRows(settings);

            Assert.That(rows.Select(row => row.key), Is.EqualTo(new[]
            {
                PublishMatrixProjection.UploadRowKey(combination.id, combination.blueprintId)
            }));
            Assert.That(rows.Single().platforms, Has.All.Not.Null);
        }

        [Test]
        public void IsolatedDeletionFailureDoesNotStopUploadAndSharedFailurePausesAllWork()
        {
            var enabled = AddCombination("upload", CombinationDecision.Enabled, true, "bp-upload", "Upload");
            settings.FindPlatform(enabled.id, UploadPlatform.Android).selected = false;
            settings.FindPlatform(enabled.id, UploadPlatform.IOS).selected = false;
            var removed = AddCombination("removed", CombinationDecision.Enabled, false, "bp-removed", "Removed");
            var deletion = settings.EnsureDeletionRecord(removed.id, removed.blueprintId, "Removed", DeletionReason.CombinationRemoved);
            deletion.selected = true;
            string uploadKey = DemoPipeline.RunPlatformKey(settings.FindPlatform(enabled.id, UploadPlatform.Windows));
            string deletionKey = AvatarPresetSettings.DeletionKey(removed.id, removed.blueprintId);
            settings.runPlatformKeys.Add(uploadKey);
            settings.runDeletionKeys.Add(deletionKey);
            settings.runRowKeys.AddRange(PublishMatrixProjection.BuildSelectionRows(settings).Select(x => x.key));
            DemoPipeline.Queue(settings, enabled, true, false, new HashSet<string> { uploadKey });
            DemoPipeline.QueueDeletion(settings, new[] { deletionKey });
            deletion.injectFailure = true;
            for (int i = 0; i < 5; i++) DemoPipeline.Tick(settings, 3f);

            Assert.That(settings.FindPlatform(enabled.id, UploadPlatform.Windows).upload, Is.EqualTo(OperationStatus.Uploaded));
            Assert.That(deletion.status, Is.EqualTo(DeletionStatus.DeleteFailed));
            Assert.That(PublishMatrixProjection.RetryableCount(settings), Is.EqualTo(1));
            var unconfirmed = settings.EnsureDeletionRecord("not-confirmed", "bp-not-confirmed", "Not confirmed", DeletionReason.Disabled);
            DemoPipeline.Queue(settings, enabled, false, true, new HashSet<string>(settings.runPlatformKeys, StringComparer.Ordinal));
            DemoPipeline.QueueDeletion(settings, new[] { deletionKey }, true);
            Assert.That(settings.FindPlatform(enabled.id, UploadPlatform.Windows).upload, Is.EqualTo(OperationStatus.Uploaded),
                "Retry does not queue a successful upload again.");
            Assert.That(settings.runDeletionKeys, Is.EqualTo(new[] { deletionKey }), "Deletion retry cannot expand the confirmed scope.");
            Assert.That(deletion.status, Is.EqualTo(DeletionStatus.Queued));
            Assert.That(unconfirmed.status, Is.EqualTo(DeletionStatus.NotStarted));

            var shared = AddCombination("shared", CombinationDecision.Enabled, true, "bp-shared", "Shared");
            settings.FindPlatform(shared.id, UploadPlatform.Android).selected = false;
            settings.FindPlatform(shared.id, UploadPlatform.IOS).selected = false;
            DemoPipeline.Queue(settings, shared);
            var before = settings.FindPlatform(shared.id, UploadPlatform.Windows).build;
            DemoPipeline.PauseForSharedFailure(settings);
            DemoPipeline.Tick(settings, 5f);
            Assert.That(settings.FindPlatform(shared.id, UploadPlatform.Windows).build, Is.EqualTo(before));
            DemoPipeline.ResumeAfterSharedFailure(settings);
            DemoPipeline.Tick(settings, 3f);
            Assert.That(settings.FindPlatform(shared.id, UploadPlatform.Windows).build, Is.EqualTo(OperationStatus.Built));
        }

        [Test]
        public void CancelAtVerifyingReconcilesUncertainUploadAndDeletionBeforeRetry()
        {
            var enabled = AddCombination("upload", CombinationDecision.Enabled, true, "bp-upload", "Upload");
            settings.FindPlatform(enabled.id, UploadPlatform.Android).selected = false;
            settings.FindPlatform(enabled.id, UploadPlatform.IOS).selected = false;
            var disabled = AddCombination("delete", CombinationDecision.Disabled, true, "bp-delete", "Delete");
            var deletion = settings.EnsureDeletionRecord(disabled.id, disabled.blueprintId, "Delete", DeletionReason.Disabled);
            string uploadKey = DemoPipeline.RunPlatformKey(settings.FindPlatform(enabled.id, UploadPlatform.Windows));
            string deletionKey = AvatarPresetSettings.DeletionKey(disabled.id, disabled.blueprintId);
            var upload = settings.FindPlatform(enabled.id, UploadPlatform.Windows);
            upload.build = OperationStatus.Built;
            upload.upload = OperationStatus.Verifying;
            upload.attemptId = "attempt-upload";
            deletion.status = DeletionStatus.Verifying;
            deletion.attemptId = "attempt-delete";
            Assert.That(settings.FindPlatform(enabled.id, UploadPlatform.Windows).upload, Is.EqualTo(OperationStatus.Verifying));
            Assert.That(deletion.status, Is.EqualTo(DeletionStatus.Verifying));
            DemoPipeline.Cancel(settings);
            Assert.That(settings.FindPlatform(enabled.id, UploadPlatform.Windows).outcomeUncertain, Is.True);
            Assert.That(deletion.outcomeUncertain, Is.True);

            DemoPipeline.Queue(settings, enabled, false, true, new HashSet<string> { uploadKey });
            DemoPipeline.QueueDeletion(settings, new[] { deletionKey }, true);

            Assert.That(settings.FindPlatform(enabled.id, UploadPlatform.Windows).upload, Is.EqualTo(OperationStatus.Uploaded));
            Assert.That(deletion.status, Is.EqualTo(DeletionStatus.Deleted));
            Assert.That(settings.FindPlatform(enabled.id, UploadPlatform.Windows).attemptId, Is.Not.Empty);
        }

        [Test]
        public void PendingReappearanceCancelsDeletionAndDoesNotReconcileItAsDeleted()
        {
            var combination = AddCombination("reappeared", CombinationDecision.Pending, true, "bp-old", "Reappeared");
            var deletion = settings.EnsureDeletionRecord(combination.id, "bp-old", "Reappeared", DeletionReason.CombinationRemoved);
            deletion.status = DeletionStatus.Deleting;
            DemoPipeline.Tick(settings, 1f);
            Assert.That(deletion.status, Is.EqualTo(DeletionStatus.Canceled));
            Assert.That(deletion.outcomeUncertain, Is.False);

            deletion.status = DeletionStatus.Verifying;
            deletion.outcomeUncertain = true;
            DemoPipeline.ReconcileUncertain(settings);

            Assert.That(deletion.status, Is.EqualTo(DeletionStatus.Canceled));
            Assert.That(deletion.outcomeUncertain, Is.False);
            Assert.That(settings.FindPlatform(combination.id, UploadPlatform.Windows).upload, Is.EqualTo(OperationStatus.NotStarted));
            Assert.That(combination.blueprintId, Is.EqualTo("bp-old"));
        }

        [Test]
        public void RestartRecoveryRequeuesInterruptedWorkAndCompletesVerifyingDeletion()
        {
            var enabled = AddCombination("upload", CombinationDecision.Enabled, true, "bp-upload", "Upload");
            var state = settings.FindPlatform(enabled.id, UploadPlatform.Windows);
            state.build = OperationStatus.Building;
            state.upload = OperationStatus.Uploading;
            var deletion = settings.EnsureDeletionRecord("removed", "bp-removed", "Removed", DeletionReason.CombinationRemoved);
            deletion.status = DeletionStatus.Deleting;
            DemoPipeline.RecoverInterrupted(settings);
            Assert.That(state.build, Is.EqualTo(OperationStatus.Queued));
            Assert.That(state.upload, Is.EqualTo(OperationStatus.Queued));
            Assert.That(deletion.status, Is.EqualTo(DeletionStatus.Queued));

            deletion.status = DeletionStatus.Verifying;
            DemoPipeline.RecoverInterrupted(settings);
            DemoPipeline.Tick(settings, 0f);
            Assert.That(deletion.status, Is.EqualTo(DeletionStatus.Deleted));
        }

        [Test]
        public void VariableRowsUseSharedOffsetsForWrappingAndVirtualizationAtNarrowWidths()
        {
            var heights = new[] { 68f, 104f, 68f, 140f, 80f };
            var offsets = PrototypeLayout.PublishRowOffsets(heights);
            Assert.That(PrototypeLayout.PublishRowsHeight(heights), Is.EqualTo(460f));
            Assert.That(PrototypeLayout.PublishRowTop(heights, 3), Is.EqualTo(240f));
            Assert.That(PrototypeLayout.PublishOffsetHeight(offsets), Is.EqualTo(460f));
            Assert.That(PrototypeLayout.PublishRowTopFromOffsets(offsets, 3), Is.EqualTo(240f));
            Assert.That(PrototypeLayout.VisiblePublishRowsFromOffsets(0f, 68f, offsets), Is.EqualTo(new Vector2Int(0, 1)));
            Assert.That(PrototypeLayout.VisiblePublishRowsFromOffsets(68f, 104f, offsets), Is.EqualTo(new Vector2Int(1, 2)));
            Assert.That(PrototypeLayout.VisiblePublishRowsFromOffsets(240f, 140f, offsets), Is.EqualTo(new Vector2Int(3, 4)));
            Assert.That(PrototypeLayout.VisiblePublishRowsFromOffsets(-100f, 30f, offsets), Is.EqualTo(new Vector2Int(0, 1)));
            Assert.That(PrototypeLayout.VisiblePublishRowsFromOffsets(1000f, 50f, offsets), Is.EqualTo(new Vector2Int(5, 5)));

            const string wrappedName = "A long wrapped avatar name that must stay inside the row";
            float narrowNameHeight = DeterministicWrappedNameHeight(wrappedName, 126f);
            float wideNameHeight = DeterministicWrappedNameHeight(wrappedName, 260f);
            Assert.That(narrowNameHeight, Is.GreaterThan(wideNameHeight));
            Assert.That(PrototypeLayout.PublishRowHeight(narrowNameHeight, 68f, 68f), Is.EqualTo(Mathf.Max(68f, narrowNameHeight + 27f)));

            float savedPreference = 210f;
            Assert.That(PrototypeLayout.ClampPublishPaneHeight(savedPreference, 320f), Is.EqualTo(savedPreference));
            Assert.That(PrototypeLayout.ClampPublishPaneHeight(savedPreference, 180f), Is.EqualTo(84f));
            Assert.That(PrototypeLayout.ClampPublishPaneHeight(savedPreference, 50f), Is.EqualTo(0f),
                "The visible pane never extends outside an extremely short viewport.");
            Assert.That(savedPreference, Is.EqualTo(210f), "Resize clamps the visible pane without changing the persisted preference.");
        }

        [Test]
        public void ErrorNavigationWrapsAndPaneHeightPersistsAcrossSettingsSerialization()
        {
            Assert.That(PublishMatrixProjection.NextErrorIndex(0, -1, 3), Is.EqualTo(2));
            Assert.That(PublishMatrixProjection.NextErrorIndex(2, 1, 3), Is.Zero);
            Assert.That(PublishMatrixProjection.NextErrorIndex(-1, -1, 3), Is.EqualTo(2));
            Assert.That(PublishMatrixProjection.NextErrorIndex(-1, 1, 3), Is.Zero);
            Assert.That(PublishMatrixProjection.NextErrorIndex(0, 1, 0), Is.EqualTo(-1));
            Assert.That(PublishMatrixProjection.CanNavigateErrors(1), Is.False);
            Assert.That(PublishMatrixProjection.CanNavigateErrors(2), Is.True);

            settings.errorCombinationId = "avatar";
            settings.errorBlueprintId = "bp-avatar";
            settings.errorPlatform = UploadPlatform.Android;
            settings.errorDetailHeight = 238f;
            var json = EditorJsonUtility.ToJson(settings);
            var restored = ScriptableObject.CreateInstance<AvatarPresetSettings>();
            try
            {
                EditorJsonUtility.FromJsonOverwrite(json, restored);
                Assert.That(restored.errorCombinationId, Is.EqualTo("avatar"));
                Assert.That(restored.errorBlueprintId, Is.EqualTo("bp-avatar"));
                Assert.That(restored.errorPlatform, Is.EqualTo(UploadPlatform.Android));
                Assert.That(restored.errorDetailHeight, Is.EqualTo(238f));
            }
            finally
            {
                Object.DestroyImmediate(restored);
            }
        }

        CombinationRecord AddCombination(string id, CombinationDecision decision, bool present, string blueprintId, string name)
        {
            var combination = new CombinationRecord
            {
                id = id,
                decision = decision,
                wasPresent = present,
                blueprintId = blueprintId,
                historicalName = present ? "" : name,
                nameOverride = name
            };
            settings.combinations.Add(combination);
            settings.EnsurePlatformRecords(id);
            return combination;
        }

        static float DeterministicWrappedNameHeight(string text, float width)
        {
            const float averageCharacterWidth = 7f;
            const float lineHeight = 18f;
            int lines = Mathf.Max(1, Mathf.CeilToInt((text ?? "").Length * averageCharacterWidth / Mathf.Max(1f, width)));
            return lines * lineHeight;
        }

        static void RunToCompletion(AvatarPresetSettings settings, int ticks)
        {
            for (int index = 0; index < ticks; index++) DemoPipeline.Tick(settings, 3f);
        }
    }
}
