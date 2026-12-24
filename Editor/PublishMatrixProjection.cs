using System;
using System.Collections.Generic;
using System.Linq;

namespace UdonWorks.AvatarPresetUploader
{
    internal sealed class PublishMatrixRow
    {
        internal string key;
        internal string combinationId;
        internal string blueprintId;
        internal string name;
        internal CombinationRecord combination;
        internal DeletionRecord deletion;
        internal PlatformRecord[] platforms;
        internal bool isDeletion => deletion != null;
    }

    internal static class PublishMatrixProjection
    {
        internal static string UploadRowKey(string combinationId, string blueprintId) =>
            "U\u001f" + AvatarPresetSettings.DeletionKey(combinationId, blueprintId);

        internal static string DeletionRowKey(string combinationId, string blueprintId) =>
            "D\u001f" + AvatarPresetSettings.DeletionKey(combinationId, blueprintId);

        internal static List<PublishMatrixRow> BuildSelectionRows(AvatarPresetSettings settings)
        {
            CombinationEngine.SyncDeletionRecords(settings);
            var rows = new List<PublishMatrixRow>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var combination in settings.combinations)
            {
                if (combination.wasPresent && combination.decision == CombinationDecision.Enabled)
                {
                    AddUploadRow(settings, rows, seen, combination, combination.blueprintId);
                    continue;
                }
                if (combination.wasPresent && combination.decision == CombinationDecision.Pending) continue;
                foreach (var deletion in settings.deletions.Where(x => x.combinationId == combination.id && x.status != DeletionStatus.Deleted))
                    AddDeletionRow(settings, rows, seen, deletion);
            }
            foreach (var deletion in settings.deletions.Where(x => settings.FindCombination(x.combinationId) == null && x.status != DeletionStatus.Deleted))
                AddDeletionRow(settings, rows, seen, deletion);
            return rows;
        }

        internal static List<PublishMatrixRow> BuildRunRows(AvatarPresetSettings settings)
        {
            var rows = new List<PublishMatrixRow>();
            var rowKeys = settings.runRowKeys;
            if (rowKeys == null || rowKeys.Count == 0)
            {
                rowKeys = new List<string>();
                var seen = new HashSet<string>(StringComparer.Ordinal);
                foreach (var key in settings.runPlatformKeys)
                {
                    int separator = key == null ? -1 : key.LastIndexOf('|');
                    if (separator <= 0) continue;
                    var combination = settings.FindCombination(key.Substring(0, separator));
                    if (combination == null) continue;
                    string rowKey = UploadRowKey(combination.id, combination.blueprintId);
                    if (seen.Add(rowKey)) rowKeys.Add(rowKey);
                }
                foreach (var key in settings.runDeletionKeys)
                {
                    int separator = key == null ? -1 : key.IndexOf('\u001f');
                    if (separator < 0) continue;
                    string rowKey = DeletionRowKey(key.Substring(0, separator), key.Substring(separator + 1));
                    if (seen.Add(rowKey)) rowKeys.Add(rowKey);
                }
            }
            foreach (var key in rowKeys)
            {
                if (string.IsNullOrEmpty(key) || key.Length < 3) continue;
                string identity = key.Substring(2);
                int separator = identity.IndexOf('\u001f');
                if (separator < 0) continue;
                string combinationId = identity.Substring(0, separator);
                string blueprintId = identity.Substring(separator + 1);
                if (key[0] == 'D')
                {
                    var deletion = settings.FindDeletion(combinationId, blueprintId);
                    if (deletion != null) AddDeletionRow(settings, rows, null, deletion, true);
                }
                else
                {
                    var combination = settings.FindCombination(combinationId);
                    if (combination != null) AddUploadRow(settings, rows, null, combination, blueprintId, true);
                }
            }
            return rows;
        }

        private static void AddUploadRow(AvatarPresetSettings settings, List<PublishMatrixRow> rows,
            HashSet<string> seen, CombinationRecord combination, string blueprintId, bool allowPending = false)
        {
            if (combination == null || !allowPending && combination.decision == CombinationDecision.Pending) return;
            string key = UploadRowKey(combination.id, blueprintId);
            if (seen != null && !seen.Add(key)) return;
            rows.Add(new PublishMatrixRow
            {
                key = key,
                combinationId = combination.id,
                blueprintId = blueprintId ?? "",
                name = settings.DisplayName(combination),
                combination = combination,
                platforms = AvatarPresetSettings.AllPlatforms.Select(platform => settings.FindPlatform(combination.id, platform)).ToArray()
            });
        }

        private static void AddDeletionRow(AvatarPresetSettings settings, List<PublishMatrixRow> rows,
            HashSet<string> seen, DeletionRecord deletion, bool allowCompleted = false)
        {
            if (deletion == null || !allowCompleted && deletion.status == DeletionStatus.Deleted) return;
            var combination = settings.FindCombination(deletion.combinationId);
            if (!allowCompleted && combination != null && combination.wasPresent &&
                combination.decision == CombinationDecision.Pending) return;
            string key = DeletionRowKey(deletion.combinationId, deletion.blueprintId);
            if (seen != null && !seen.Add(key)) return;
            rows.Add(new PublishMatrixRow
            {
                key = key,
                combinationId = deletion.combinationId,
                blueprintId = deletion.blueprintId,
                name = combination == null ? deletion.historicalName : settings.DisplayName(combination),
                combination = combination,
                deletion = deletion,
                platforms = AvatarPresetSettings.AllPlatforms.Select(platform => settings.FindPlatform(deletion.combinationId, platform)).ToArray()
            });
        }

        internal static bool IsParticipant(AvatarPresetSettings settings, PublishMatrixRow row)
        {
            if (row.isDeletion) return settings.runDeletionKeys.Contains(AvatarPresetSettings.DeletionKey(row.combinationId, row.blueprintId));
            return row.platforms.Any(x => IsPlatformParticipant(settings, x));
        }

        internal static bool IsPlatformParticipant(AvatarPresetSettings settings, PlatformRecord state) =>
            state != null && settings.runPlatformKeys.Contains(DemoPipeline.RunPlatformKey(state));

        internal static int SelectedUploadCount(IEnumerable<PublishMatrixRow> rows) =>
            rows.Where(x => !x.isDeletion).SelectMany(x => x.platforms).Count(x => x != null && x.selected);

        internal static int SelectedDeletionCount(IEnumerable<PublishMatrixRow> rows) =>
            rows.Count(x => x.isDeletion && x.deletion.selected);

        internal static int SelectedAvatarCount(IEnumerable<PublishMatrixRow> rows) =>
            rows.Count(x => x.isDeletion ? x.deletion.selected : x.platforms.Any(p => p != null && p.selected));

        internal static int RetryableCount(AvatarPresetSettings settings)
        {
            int upload = settings.runPlatformKeys
                .Select(key => settings.platforms.FirstOrDefault(x => DemoPipeline.RunPlatformKey(x) == key))
                .Count(x => x != null && x.upload != OperationStatus.Uploaded && !string.IsNullOrEmpty(x.attemptId) &&
                    IsUploadEligible(settings.FindCombination(x.combinationId)));
            int deletion = settings.runDeletionKeys
                .Select(settings.FindDeletionByKey)
                .Count(x => x != null && x.status != DeletionStatus.Deleted && !string.IsNullOrEmpty(x.attemptId) &&
                    IsDeletionStillEligible(settings.FindCombination(x.combinationId)));
            return upload + deletion;
        }

        private static bool IsUploadEligible(CombinationRecord combination) =>
            combination != null && combination.wasPresent && combination.decision == CombinationDecision.Enabled;

        private static bool IsDeletionStillEligible(CombinationRecord combination) =>
            combination == null || !combination.wasPresent ||
                (combination.decision != CombinationDecision.Pending && combination.decision != CombinationDecision.Enabled);

        internal static PublishRunSummary GetRunSummary(AvatarPresetSettings settings)
        {
            var result = new PublishRunSummary { total = settings.runPlatformKeys.Count + settings.runDeletionKeys.Count };
            foreach (var key in settings.runPlatformKeys)
            {
                var state = settings.platforms.FirstOrDefault(x => DemoPipeline.RunPlatformKey(x) == key);
                if (state == null) continue;
                if (state.upload == OperationStatus.Uploaded) result.succeeded++;
                else if (state.build == OperationStatus.BuildFailed || state.upload == OperationStatus.UploadFailed) result.failed++;
                else if (state.build == OperationStatus.Canceled || state.upload == OperationStatus.Canceled) result.canceled++;
                else if (state.build == OperationStatus.Queued || state.upload == OperationStatus.Queued) result.queued++;
                else if (state.build == OperationStatus.Building || state.build == OperationStatus.Built ||
                    state.upload == OperationStatus.Uploading || state.upload == OperationStatus.Verifying) result.running++;
            }
            foreach (var key in settings.runDeletionKeys)
            {
                var deletion = settings.FindDeletionByKey(key);
                if (deletion == null) continue;
                if (deletion.status == DeletionStatus.Deleted) result.succeeded++;
                else if (deletion.status == DeletionStatus.DeleteFailed) result.failed++;
                else if (deletion.status == DeletionStatus.Canceled) result.canceled++;
                else if (deletion.status == DeletionStatus.Queued) result.queued++;
                else if (deletion.status == DeletionStatus.Deleting || deletion.status == DeletionStatus.Verifying) result.running++;
            }
            result.processed = result.succeeded + result.failed + result.canceled;
            return result;
        }

        internal static PublishSelectionAggregate Aggregate(IEnumerable<bool> values)
        {
            var snapshot = values.ToList();
            bool any = snapshot.Any(x => x);
            bool all = snapshot.Count > 0 && snapshot.All(x => x);
            return new PublishSelectionAggregate(all, any, any && !all);
        }

        internal static PublishSelectionAggregate AggregateWholeTable(IEnumerable<PublishMatrixRow> rows)
        {
            return Aggregate(rows.SelectMany(row => row.isDeletion
                ? new[] { row.deletion.selected }
                : row.platforms.Where(platform => platform != null).Select(platform => platform.selected)));
        }

        internal static int NextErrorIndex(int currentIndex, int direction, int count)
        {
            if (count <= 0) return -1;
            if (currentIndex < 0 || currentIndex >= count) return direction < 0 ? count - 1 : 0;
            return (currentIndex + (direction < 0 ? -1 : 1) + count) % count;
        }

        internal static bool CanNavigateErrors(int count) => count > 1;

        internal static bool SameErrorIdentity(bool candidateDeletion, string candidateCombinationId,
            UploadPlatform candidatePlatform, string candidateBlueprintId, bool currentDeletion,
            string currentCombinationId, UploadPlatform currentPlatform, string currentBlueprintId)
        {
            return candidateDeletion == currentDeletion && candidateCombinationId == currentCombinationId &&
                candidateBlueprintId == currentBlueprintId && (candidateDeletion || candidatePlatform == currentPlatform);
        }

        internal static void SetRowSelection(PublishMatrixRow row, bool selected, bool skipLatest)
        {
            if (row.isDeletion)
            {
                row.deletion.selected = selected;
                row.deletion.selectionOverridden = true;
                return;
            }
            DemoPipeline.SetSelections(row.platforms.Where(x => x != null), selected, selected && skipLatest);
        }

        internal static void SetColumnSelection(IEnumerable<PublishMatrixRow> rows, UploadPlatform platform,
            bool selected, bool skipLatest)
        {
            int index = Array.IndexOf(AvatarPresetSettings.AllPlatforms, platform);
            if (index < 0) return;
            var targets = rows.Where(x => !x.isDeletion && index < x.platforms.Length)
                .Select(x => x.platforms[index]).Where(x => x != null);
            DemoPipeline.SetSelections(targets, selected, selected && skipLatest);
        }

        internal static void ResetRecommendations(AvatarPresetSettings settings)
        {
            foreach (var state in settings.platforms)
            {
                state.selected = DemoPipeline.Freshness(state) != DemoFreshness.Latest ||
                    state.build == OperationStatus.BuildFailed || state.upload == OperationStatus.UploadFailed;
                state.selectionOverridden = false;
            }
            foreach (var deletion in settings.deletions.Where(x => x.status != DeletionStatus.Deleted))
            {
                deletion.selected = deletion.reason == DeletionReason.Disabled;
                deletion.selectionOverridden = false;
            }
        }

        internal static PublishWholeSelectionPlan CreateWholeSelectionPlan(IEnumerable<PublishMatrixRow> rows, bool selected)
        {
            var snapshot = rows.ToList();
            var uploads = snapshot.Where(x => !x.isDeletion).SelectMany(x => x.platforms).Where(x => x != null).ToList();
            var deletions = snapshot.Where(x => x.isDeletion).Select(x => x.deletion).ToList();
            return new PublishWholeSelectionPlan(selected, uploads, deletions);
        }
    }

    internal sealed class PublishWholeSelectionPlan
    {
        readonly bool selected;
        readonly List<PlatformRecord> uploads;
        readonly List<DeletionRecord> deletions;

        internal PublishWholeSelectionPlan(bool selected, List<PlatformRecord> uploads, List<DeletionRecord> deletions)
        {
            this.selected = selected;
            this.uploads = uploads;
            this.deletions = deletions;
        }

        internal int UploadCount => uploads.Count;
        internal IEnumerable<PlatformRecord> UploadTargets => uploads;
        internal int NewlySelectedDeletionCount => selected ? deletions.Count(x => !x.selected) : 0;
        internal int NewlySelectedRemovedCount => selected
            ? deletions.Count(x => !x.selected && x.reason == DeletionReason.CombinationRemoved)
            : 0;
        internal int NewlySelectedDisabledCount => NewlySelectedDeletionCount - NewlySelectedRemovedCount;
        internal int NewlySelectedLatestCount => selected ? DemoPipeline.CountNewLatestSelections(uploads) : 0;

        internal bool Apply(bool deletionConfirmed, bool latestCanceled, bool nonLatestOnly)
        {
            if (selected && (NewlySelectedRemovedCount > 0 && !deletionConfirmed || latestCanceled)) return false;
            DemoPipeline.SetSelections(uploads, selected, selected && nonLatestOnly);
            foreach (var deletion in deletions)
            {
                deletion.selected = selected;
                deletion.selectionOverridden = true;
            }
            return true;
        }
    }

    internal struct PublishSelectionAggregate
    {
        internal readonly bool all;
        internal readonly bool any;
        internal readonly bool mixed;

        internal PublishSelectionAggregate(bool all, bool any, bool mixed)
        {
            this.all = all;
            this.any = any;
            this.mixed = mixed;
        }
    }

    internal struct PublishRunSummary
    {
        internal int total, processed, succeeded, running, failed, queued, canceled;
    }
}
