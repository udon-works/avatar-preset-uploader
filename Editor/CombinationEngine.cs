using System;
using System.Collections.Generic;
using System.Linq;

namespace UdonWorks.AvatarPresetUploader
{
    public enum PendingAction { Recommendations, EnableAll, DisableAll }
    public sealed class PendingConfirmationResult
    {
        public int enabled, disabled, skipped;
        public int Applied { get { return enabled + disabled; } }
    }

    public static class CombinationFilterEngine
    {
        public static List<CombinationRecord> Filter(AvatarPresetSettings settings)
        {
            var valid = new HashSet<string>(settings.groups.Where(g => g != null && g.options != null).SelectMany(g => g.options).Where(o => o != null).Select(o => o.id), StringComparer.Ordinal);
            var choices = settings.optionFilters.Where(x => x != null && valid.Contains(x.optionId)).GroupBy(x => x.optionId).ToDictionary(x => x.Key, x => x.Last().choice, StringComparer.Ordinal);
            var matches = settings.groupMatches.Where(x => x != null).GroupBy(x => x.groupId).ToDictionary(x => x.Key, x => x.Last().matchAll, StringComparer.Ordinal);
            return settings.combinations.Where(c => c.wasPresent && Matches(settings, c, choices, matches)).ToList();
        }

        static bool Matches(AvatarPresetSettings settings, CombinationRecord c, Dictionary<string, FilterChoice> choices, Dictionary<string, bool> matches)
        {
            if (settings.filterMode == CombinationFilterMode.SearchByName && !string.IsNullOrWhiteSpace(settings.search) && settings.DisplayName(c).IndexOf(settings.search, StringComparison.OrdinalIgnoreCase) < 0) return false;
            if (settings.filterMode == CombinationFilterMode.FilterByOptions)
            foreach (var group in settings.groups.Where(g => g != null && g.options != null))
            {
                var included = group.options.Where(o => o != null && choices.ContainsKey(o.id) && choices[o.id] == FilterChoice.Include).Select(o => o.id).ToList();
                var excluded = group.options.Where(o => o != null && choices.ContainsKey(o.id) && choices[o.id] == FilterChoice.Exclude).Select(o => o.id).ToList();
                if (excluded.Any(c.optionIds.Contains)) return false;
                bool all = group.mode == GroupMode.MultipleAllowed && matches.ContainsKey(group.id) && matches[group.id];
                if (included.Count > 0 && (all ? included.Any(id => !c.optionIds.Contains(id)) : included.All(id => !c.optionIds.Contains(id)))) return false;
            }
            if (settings.decisionFilter >= 0 && (int)c.decision != settings.decisionFilter) return false;
            if (settings.pendingHistoryFilter == 0 && (c.decision != CombinationDecision.Pending || c.confirmedBefore) || settings.pendingHistoryFilter == 1 && (c.decision != CombinationDecision.Pending || !c.confirmedBefore)) return false;
            if (settings.uploadFilter >= 0)
            {
                bool latest = settings.platforms.Any(p => p.combinationId == c.id && DemoPipeline.Freshness(p) == DemoFreshness.Latest);
                bool failed = settings.platforms.Any(p => p.combinationId == c.id && (p.build == OperationStatus.BuildFailed || p.upload == OperationStatus.UploadFailed));
                if (settings.uploadFilter == 0 && latest || settings.uploadFilter == 1 && !latest || settings.uploadFilter == 2 && !failed) return false;
            }
            return true;
        }

        public static bool IsUnfiltered(AvatarPresetSettings settings, IEnumerable<CombinationRecord> filtered)
        {
            var all = settings.combinations.Where(c => c.wasPresent).Select(c => c.id).OrderBy(x => x, StringComparer.Ordinal).ToArray();
            var shown = filtered.Select(c => c.id).OrderBy(x => x, StringComparer.Ordinal).ToArray();
            return all.SequenceEqual(shown, StringComparer.Ordinal);
        }

        public static List<CombinationRecord> PendingReview(IEnumerable<CombinationRecord> filtered) { return filtered.Where(c => c.decision == CombinationDecision.Pending).ToList(); }
        public static List<CombinationRecord> Regular(IEnumerable<CombinationRecord> filtered, bool includePending) { return filtered.Where(c => includePending || c.decision != CombinationDecision.Pending).ToList(); }
        public static bool UpdatePendingReviewPresentation(AvatarPresetSettings settings)
        {
            var ids = Filter(settings).Where(x => x.decision == CombinationDecision.Pending).Select(x => x.id).OrderBy(x => x, StringComparer.Ordinal).ToList();
            bool created = ids.Except(settings.observedPendingIds, StringComparer.Ordinal).Any();
            bool expanded = settings.pendingReviewExpanded;
            bool changed = !ids.SequenceEqual(settings.observedPendingIds, StringComparer.Ordinal) || settings.pendingReviewHadItems != (ids.Count > 0);
            if (ids.Count > 0 && (!settings.pendingReviewHadItems || created)) settings.pendingReviewExpanded = true;
            settings.pendingReviewHadItems = ids.Count > 0;
            settings.observedPendingIds = ids;
            return changed || expanded != settings.pendingReviewExpanded;
        }
    }

    public static class CombinationEngine
    {
        public static string CanonicalId(IEnumerable<string> optionIds)
        {
            var ordered = optionIds.Where(x => !string.IsNullOrEmpty(x)).Distinct().OrderBy(x => x, StringComparer.Ordinal).ToArray();
            return ordered.Length == 0 ? "comb-empty" : "comb-" + string.Join("-", ordered);
        }

        public static List<List<string>> Generate(AvatarPresetSettings settings)
        {
            var results = new List<List<string>> { new List<string>() };
            foreach (var group in settings.groups)
            {
                var variants = new List<List<string>> { new List<string>() };
                if (group.mode == GroupMode.ChooseOne)
                    foreach (var option in group.options) variants.Add(new List<string> { option.id });
                else BuildSubsets(group.options, 0, new List<string>(), variants);
                var next = new List<List<string>>();
                foreach (var existing in results)
                    foreach (var variant in variants)
                    {
                        var combined = new List<string>(existing);
                        combined.AddRange(variant);
                        if (!ViolatesRules(combined, settings.rules)) next.Add(combined);
                    }
                results = next;
            }
            return results;
        }

        private static void BuildSubsets(List<PresetOption> options, int index, List<string> selected, List<List<string>> output)
        {
            if (index == options.Count) { if (selected.Count > 0) output.Add(new List<string>(selected)); return; }
            BuildSubsets(options, index + 1, selected, output);
            selected.Add(options[index].id);
            BuildSubsets(options, index + 1, selected, output);
            selected.RemoveAt(selected.Count - 1);
        }

        private static bool ViolatesRules(List<string> ids, List<ExclusionRule> rules)
        {
            foreach (var rule in rules)
                if (!string.IsNullOrEmpty(rule.firstOptionId) && !string.IsNullOrEmpty(rule.secondOptionId) && ids.Contains(rule.firstOptionId) && ids.Contains(rule.secondOptionId)) return true;
            return false;
        }

        public static void Reconcile(AvatarPresetSettings settings)
        {
            var generated = Generate(settings);
            var now = new HashSet<string>(generated.Select(CanonicalId), StringComparer.Ordinal);
            foreach (var record in settings.combinations)
            {
                if (record.wasPresent && !now.Contains(record.id))
                {
                    var priorName = settings.DisplayName(record);
                    if (!string.IsNullOrWhiteSpace(priorName) && !AvatarPresetSettings.IsAutomaticEmptyCombinationName(record)) record.historicalName = priorName;
                    record.wasPresent = false;
                    if (record.decision != CombinationDecision.Pending)
                    {
                        record.confirmedBefore = true;
                        record.lastConfirmedEnabled = record.decision == CombinationDecision.Enabled;
                    }
                }
            }
            foreach (var ids in generated)
            {
                var id = CanonicalId(ids);
                var record = settings.FindCombination(id);
                if (record == null)
                {
                    record = new CombinationRecord
                    {
                        id = id, optionIds = new List<string>(ids), decision = CombinationDecision.Pending,
                        recommendedEnabled = true, wasPresent = true,
                        blueprintId = DemoBlueprintId(id)
                    };
                    settings.combinations.Add(record);
                }
                else if (!record.wasPresent)
                {
                    record.optionIds = new List<string>(ids);
                    record.decision = CombinationDecision.Pending;
                    record.recommendedEnabled = record.confirmedBefore ? record.lastConfirmedEnabled : true;
                    record.wasPresent = true;
                }
                else record.optionIds = new List<string>(ids);
                settings.EnsurePlatformRecords(id);
                foreach (var platform in AvatarPresetSettings.AllPlatforms)
                {
                    var state = settings.FindPlatform(id, platform);
                    if (state != null && !state.selectionOverridden)
                        state.selected = state.freshness != DemoFreshness.Latest;
                }
            }
            foreach (var record in settings.combinations.Where(x => x.wasPresent && x.decision != CombinationDecision.Disabled && string.IsNullOrEmpty(x.blueprintId)))
                record.blueprintId = NextDemoBlueprintId(record);
            foreach (var duplicate in settings.combinations.GroupBy(x => x.blueprintId, StringComparer.Ordinal).Where(x => x.Count() > 1))
                foreach (var record in duplicate.Where(x => x.wasPresent && x.decision != CombinationDecision.Disabled))
                    record.blueprintId = NextDemoBlueprintId(record);
            var selected = settings.FindCombination(settings.selectedCombinationId);
            if (selected == null || !selected.wasPresent)
            {
                if (settings.selectionClearedExplicitly) settings.selectedCombinationId = "";
                else settings.selectedCombinationId = settings.combinations.FirstOrDefault(x => x.wasPresent)?.id ?? "";
            }
            SyncDeletionRecords(settings);
            var groupIds = new HashSet<string>(settings.groups.Where(x => x != null).Select(x => x.id), StringComparer.Ordinal);
            var optionIds = new HashSet<string>(settings.groups.Where(x => x != null && x.options != null).SelectMany(x => x.options).Where(x => x != null).Select(x => x.id), StringComparer.Ordinal);
            settings.optionFilters.RemoveAll(x => x == null || !optionIds.Contains(x.optionId));
            settings.groupMatches.RemoveAll(x => x == null || !groupIds.Contains(x.groupId));
            settings.expandedFilters.RemoveAll(x => !groupIds.Contains(x));
            settings.observedPendingIds.RemoveAll(id => { var item = settings.FindCombination(id); return item == null || !item.wasPresent || item.decision != CombinationDecision.Pending; });
        }

        public static Dictionary<string, string> CaptureHistoricalNames(AvatarPresetSettings settings)
        {
            var names = new Dictionary<string, string>(StringComparer.Ordinal);
            foreach (var record in settings.combinations.Where(x => x.wasPresent))
            {
                var name = settings.DisplayName(record);
                if (!string.IsNullOrWhiteSpace(name) && !AvatarPresetSettings.IsAutomaticEmptyCombinationName(record)) names[record.id] = name;
            }
            return names;
        }

        public static void RestoreHistoricalNames(AvatarPresetSettings settings, Dictionary<string, string> names)
        {
            foreach (var pair in names)
            {
                var record = settings.FindCombination(pair.Key);
                if (record != null && !record.wasPresent)
                {
                    record.historicalName = pair.Value;
                    foreach (var upload in settings.obsoleteUploads.Where(x => x.combinationId == record.id)) upload.name = pair.Value;
                    foreach (var deletion in settings.deletions.Where(x => x.combinationId == record.id)) deletion.historicalName = pair.Value;
                }
            }
        }

        public static void SyncDeletionRecords(AvatarPresetSettings settings)
        {
            DemoPipeline.ReconcileUncertain(settings);
            foreach (var combination in settings.combinations.Where(x => x.wasPresent && x.decision != CombinationDecision.Disabled && string.IsNullOrEmpty(x.blueprintId)))
                combination.blueprintId = NextDemoBlueprintId(combination);
            foreach (var state in settings.platforms)
            {
                var combination = settings.FindCombination(state.combinationId);
                if (combination != null && combination.wasPresent && !state.selectionOverridden && state.freshness != DemoFreshness.Latest)
                    state.selected = true;
            }
            var obsolete = settings.obsoleteUploads.ToList();
            var retainedLegacyRecords = new List<ObsoleteUpload>();
            foreach (var group in obsolete.GroupBy(x => AvatarPresetSettings.DeletionKey(x.combinationId, x.blueprintId), StringComparer.Ordinal))
            {
                var first = group.First();
                var combination = settings.FindCombination(first.combinationId);
                if (combination != null && combination.wasPresent && combination.decision == CombinationDecision.Pending)
                {
                    retainedLegacyRecords.AddRange(group);
                    continue;
                }
                if (combination != null && combination.wasPresent && combination.decision == CombinationDecision.Enabled)
                {
                    if (!string.IsNullOrEmpty(first.blueprintId) &&
                        !string.Equals(first.blueprintId, combination.blueprintId, StringComparison.Ordinal))
                    {
                        if (combination.blueprintHistory == null) combination.blueprintHistory = new List<string>();
                        if (!combination.blueprintHistory.Contains(first.blueprintId)) combination.blueprintHistory.Add(first.blueprintId);
                    }
                    continue;
                }
                var reason = combination != null && combination.wasPresent && combination.decision == CombinationDecision.Disabled
                    ? DeletionReason.Disabled : DeletionReason.CombinationRemoved;
                settings.EnsureDeletionRecord(first.combinationId, first.blueprintId,
                    combination == null ? first.name : settings.DisplayName(combination), reason);
            }
            settings.obsoleteUploads.Clear();
            settings.obsoleteUploads.AddRange(retainedLegacyRecords);

            foreach (var combination in settings.combinations.Where(x => x.decision == CombinationDecision.Disabled || !x.wasPresent))
            {
                if ((combination.wasPresent && combination.decision == CombinationDecision.Pending) ||
                    string.IsNullOrEmpty(combination.blueprintId)) continue;
                if (!settings.platforms.Any(x => x.combinationId == combination.id && x.upload == OperationStatus.Uploaded)) continue;
                var reason = combination.wasPresent ? DeletionReason.Disabled : DeletionReason.CombinationRemoved;
                settings.EnsureDeletionRecord(combination.id, combination.blueprintId, settings.DisplayName(combination), reason);
            }
        }

        internal static string DemoBlueprintId(string canonicalId)
        {
            return "DEMO-BP-" + (canonicalId.StartsWith("comb-", StringComparison.Ordinal) ? canonicalId.Substring(5) : canonicalId);
        }

        internal static string NextDemoBlueprintId(CombinationRecord record)
        {
            var baseId = DemoBlueprintId(record.id);
            var generation = (record.blueprintHistory == null ? 0 : record.blueprintHistory.Count) + 1;
            return generation <= 1 ? baseId : baseId + "-" + generation;
        }
    }

    public static class DemoPipeline
    {
        public static PendingConfirmationResult ConfirmPending(IEnumerable<CombinationRecord> combinations, PendingAction action)
        {
            var result = new PendingConfirmationResult();
            foreach (var combination in combinations.Where(x => x.wasPresent && x.decision == CombinationDecision.Pending))
            {
                bool enabled = action == PendingAction.Recommendations ? combination.recommendedEnabled : action == PendingAction.EnableAll;
                combination.decision = enabled ? CombinationDecision.Enabled : CombinationDecision.Disabled;
                combination.lastConfirmedEnabled = enabled;
                if (enabled) result.enabled++; else result.disabled++;
            }
            return result;
        }

        public static PendingConfirmationResult ConfirmPendingSnapshot(IEnumerable<CombinationRecord> targetSnapshot, PendingAction action)
        {
            var snapshot = targetSnapshot.ToList();
            int eligible = snapshot.Count(x => x.wasPresent && x.decision == CombinationDecision.Pending);
            var result = ConfirmPending(snapshot, action);
            result.skipped = snapshot.Count - eligible;
            return result;
        }

        public static PendingConfirmationResult ConfirmPendingSnapshot(AvatarPresetSettings settings, IEnumerable<string> targetIds, PendingAction action)
        {
            var ids = targetIds.Distinct(StringComparer.Ordinal).ToList();
            var records = ids.Select(settings.FindCombination).Where(x => x != null).ToList();
            var result = ConfirmPendingSnapshot(records, action);
            result.skipped += ids.Count - records.Count;
            return result;
        }

        public static void RecoverInterrupted(AvatarPresetSettings settings)
        {
            foreach (var state in settings.platforms)
            {
                if (state.build == OperationStatus.Building) state.build = OperationStatus.Queued;
                if (state.upload == OperationStatus.Uploading) state.upload = OperationStatus.Queued;
            }
            foreach (var deletion in settings.deletions)
                if (deletion.status == DeletionStatus.Deleting) deletion.status = DeletionStatus.Queued;
        }

        public static void Queue(AvatarPresetSettings settings, CombinationRecord combination, bool allowLatestReupload = true,
            bool requirePreviousAttempt = false, ISet<string> allowedRunKeys = null)
        {
            ReconcileUncertain(settings);
            if (combination == null || !combination.wasPresent || combination.decision != CombinationDecision.Enabled) return;
            foreach (var state in settings.platforms.Where(x => x.combinationId == combination.id && x.selected &&
                (!requirePreviousAttempt || !string.IsNullOrEmpty(x.attemptId)) &&
                (allowedRunKeys == null || allowedRunKeys.Contains(RunPlatformKey(x)))))
            {
                if (state.outcomeUncertain)
                {
                    state.outcomeUncertain = false;
                    state.build = OperationStatus.Built;
                    state.upload = OperationStatus.Uploaded;
                    state.freshness = DemoFreshness.Latest;
                    state.selected = false;
                    state.selectionOverridden = false;
                    continue;
                }
                if (state.build == OperationStatus.Queued || state.build == OperationStatus.Building || state.upload == OperationStatus.Queued || state.upload == OperationStatus.Uploading || state.upload == OperationStatus.Verifying) continue;
                if (state.upload == OperationStatus.Uploaded && !allowLatestReupload) continue;
                if (state.upload == OperationStatus.Uploaded && allowLatestReupload)
                {
                    state.build = OperationStatus.NotStarted;
                    state.upload = OperationStatus.NotStarted;
                }
                if (!string.IsNullOrEmpty(state.error))
                {
                    state.attempts.Add(new DemoAttemptRecord { attemptId = state.attemptId, build = state.build, upload = state.upload, error = state.error, rawLog = state.rawLog });
                    if (state.attempts.Count > 10) state.attempts.RemoveAt(0);
                }
                if (state.build == OperationStatus.BuildFailed) { state.build = OperationStatus.NotStarted; state.injectBuildFailure = false; }
                if (state.upload == OperationStatus.UploadFailed) { state.upload = OperationStatus.NotStarted; state.injectUploadFailure = false; }
                if (state.build == OperationStatus.Canceled) state.build = OperationStatus.NotStarted;
                if (state.upload == OperationStatus.Canceled) state.upload = OperationStatus.NotStarted;
                if (state.build == OperationStatus.Built)
                    state.upload = OperationStatus.Queued;
                else if (state.build != OperationStatus.Building && state.upload != OperationStatus.Uploading)
                {
                    state.build = OperationStatus.Queued;
                    state.upload = OperationStatus.NotStarted;
                }
                state.attemptId = Guid.NewGuid().ToString("N");
                state.progress = 0f;
                state.error = "";
                state.rawLog = "";
                state.errorTargetId = "";
            }
        }

        public static void QueueDeletion(AvatarPresetSettings settings, IEnumerable<string> confirmedKeys, bool requirePreviousAttempt = false)
        {
            ReconcileUncertain(settings);
            foreach (var key in confirmedKeys.Distinct(StringComparer.Ordinal))
            {
                var deletion = settings.FindDeletionByKey(key);
                if (deletion == null || !deletion.selected || deletion.status == DeletionStatus.Deleted ||
                    requirePreviousAttempt && string.IsNullOrEmpty(deletion.attemptId)) continue;
                if (!DeletionEligible(settings, deletion)) continue;
                if (deletion.outcomeUncertain)
                {
                    deletion.outcomeUncertain = false;
                    CompleteDeletion(settings, deletion);
                    continue;
                }
                if (deletion.status == DeletionStatus.Queued || deletion.status == DeletionStatus.Deleting || deletion.status == DeletionStatus.Verifying) continue;
                if (!string.IsNullOrEmpty(deletion.error))
                {
                    deletion.attempts.Add(new DeletionAttemptRecord
                    {
                        attemptId = deletion.attemptId,
                        status = deletion.status,
                        error = deletion.error,
                        rawLog = deletion.rawLog
                    });
                    if (deletion.attempts.Count > 10) deletion.attempts.RemoveAt(0);
                }
                deletion.status = DeletionStatus.Queued;
                deletion.attemptId = Guid.NewGuid().ToString("N");
                deletion.progress = 0f;
                deletion.error = "";
                deletion.rawLog = "";
                deletion.injectFailure = false;
            }
        }

        public static void ReconcileUncertain(AvatarPresetSettings settings)
        {
            foreach (var state in settings.platforms.Where(x => x.outcomeUncertain))
            {
                state.outcomeUncertain = false;
                state.build = OperationStatus.Built;
                state.upload = OperationStatus.Uploaded;
                state.freshness = DemoFreshness.Latest;
                state.selected = false;
                state.selectionOverridden = false;
            }
            foreach (var deletion in settings.deletions.Where(x => x.outcomeUncertain).ToList())
            {
                deletion.outcomeUncertain = false;
                if (DeletionEligible(settings, deletion)) CompleteDeletion(settings, deletion);
                else
                {
                    deletion.status = DeletionStatus.Canceled;
                    deletion.progress = 0f;
                }
            }
        }

        private static bool DeletionEligible(AvatarPresetSettings settings, DeletionRecord deletion)
        {
            var combination = settings.FindCombination(deletion.combinationId);
            return combination == null || !combination.wasPresent ||
                (combination.decision != CombinationDecision.Pending && combination.decision != CombinationDecision.Enabled);
        }

        public static void Tick(AvatarPresetSettings settings, float delta)
        {
            if (settings.sharedFailurePaused) return;
            foreach (var state in settings.platforms)
            {
                var combination = settings.FindCombination(state.combinationId);
                if (combination == null || !combination.wasPresent || combination.decision != CombinationDecision.Enabled)
                {
                    if (state.build == OperationStatus.Queued || state.build == OperationStatus.Building || state.upload == OperationStatus.Queued || state.upload == OperationStatus.Uploading || state.upload == OperationStatus.Verifying)
                    { state.build = OperationStatus.Canceled; state.upload = OperationStatus.Canceled; state.progress = 0f; }
                    continue;
                }
                if (state.upload == OperationStatus.Verifying) { state.upload = OperationStatus.Uploaded; state.freshness = DemoFreshness.Latest; state.selected = false; state.selectionOverridden = false; continue; }
                if (state.build == OperationStatus.Queued) state.build = OperationStatus.Building;
                if (state.build == OperationStatus.Building)
                {
                    state.progress += delta * .24f;
                    if (state.progress >= .5f)
                    {
                        if (state.injectBuildFailure)
                        {
                            state.build = OperationStatus.BuildFailed;
                            SetError(settings, state, "DEMO BUILD FAILURE: simulated avatar validation rejected a sample target.", "Build stage", "No SDK was called.");
                        }
                        else { state.build = OperationStatus.Built; state.progress = 0f; state.upload = OperationStatus.Queued; state.freshness = DemoFreshness.Changed; }
                    }
                }
                else if (state.upload == OperationStatus.Queued) state.upload = OperationStatus.Uploading;
                else if (state.upload == OperationStatus.Uploading)
                {
                    state.progress += delta * .2f;
                    if (state.progress >= .5f)
                    {
                        if (state.injectUploadFailure)
                        {
                            state.upload = OperationStatus.UploadFailed;
                            SetError(settings, state, "DEMO UPLOAD FAILURE: simulated service did not accept the artifact.", "Upload stage", "No network request was made.");
                        }
                        else { state.upload = OperationStatus.Verifying; state.progress = 1f; }
                    }
                }
            }
            foreach (var deletion in settings.deletions)
            {
                if (!DeletionEligible(settings, deletion))
                {
                    if (deletion.status == DeletionStatus.Queued || deletion.status == DeletionStatus.Deleting ||
                        deletion.status == DeletionStatus.Verifying)
                    {
                        deletion.status = DeletionStatus.Canceled;
                        deletion.progress = 0f;
                        deletion.outcomeUncertain = false;
                    }
                    continue;
                }
                if (deletion.status == DeletionStatus.Queued) deletion.status = DeletionStatus.Deleting;
                else if (deletion.status == DeletionStatus.Deleting)
                {
                    deletion.progress += delta * .8f;
                    if (deletion.progress >= .5f)
                    {
                        if (deletion.injectFailure)
                        {
                            deletion.status = DeletionStatus.DeleteFailed;
                            deletion.error = "DEMO DELETE FAILURE: simulated deletion could not be verified.";
                            deletion.rawLog = "[DEMO] Delete stage\n[DEMO] Injected failure for Blueprint " + deletion.blueprintId + "\nNo SDK or network request was made.";
                        }
                        else deletion.status = DeletionStatus.Verifying;
                    }
                }
                else if (deletion.status == DeletionStatus.Verifying) CompleteDeletion(settings, deletion);
            }
        }

        private static void CompleteDeletion(AvatarPresetSettings settings, DeletionRecord deletion)
        {
            deletion.status = DeletionStatus.Deleted;
            deletion.progress = 1f;
            deletion.error = "";
            var combination = settings.FindCombination(deletion.combinationId);
            bool deletesActiveBlueprint = combination == null ||
                string.Equals(combination.blueprintId, deletion.blueprintId, StringComparison.Ordinal);
            if (combination != null && !string.IsNullOrEmpty(deletion.blueprintId))
            {
                if (combination.blueprintHistory == null) combination.blueprintHistory = new List<string>();
                if (!combination.blueprintHistory.Contains(deletion.blueprintId)) combination.blueprintHistory.Add(deletion.blueprintId);
                if (deletesActiveBlueprint) combination.blueprintId = "";
            }
            if (deletesActiveBlueprint)
            {
                foreach (var state in settings.platforms.Where(x => x.combinationId == deletion.combinationId))
                {
                    state.build = OperationStatus.NotStarted;
                    state.upload = OperationStatus.NotStarted;
                    state.freshness = DemoFreshness.New;
                    state.selected = false;
                    state.selectionOverridden = false;
                    state.progress = 0f;
                    state.error = "";
                    state.rawLog = "";
                    state.errorTargetId = "";
                    state.attemptId = "";
                    state.outcomeUncertain = false;
                }
            }
            settings.obsoleteUploads.RemoveAll(x => x.combinationId == deletion.combinationId && x.blueprintId == deletion.blueprintId);
        }

        private static void SetError(AvatarPresetSettings settings, PlatformRecord state, string message, string stage, string lastLine)
        {
            state.error = message;
            state.rawLog = "[DEMO] " + stage + Environment.NewLine + "[DEMO] Injected failure for " + state.platform + Environment.NewLine + lastLine;
            var combination = settings.FindCombination(state.combinationId);
            var target = combination == null ? null : combination.optionIds.Select(settings.FindOption).Where(x => x != null)
                .SelectMany(option => Enumerable.Range(0, option.targetIds.Count).Select(index => settings.GetOptionTarget(option, index)))
                .FirstOrDefault(value => value != null);
            state.errorTargetId = AvatarPresetSettings.GetObjectId(target);
        }

        public static void Cancel(AvatarPresetSettings settings)
        {
            settings.sharedFailurePaused = false;
            foreach (var state in settings.platforms)
                if (state.build == OperationStatus.Queued || state.build == OperationStatus.Building || state.upload == OperationStatus.Queued || state.upload == OperationStatus.Uploading || state.upload == OperationStatus.Verifying)
                {
                    if (state.upload == OperationStatus.Verifying) state.outcomeUncertain = true;
                    if (state.upload == OperationStatus.Uploading || state.upload == OperationStatus.Queued || state.upload == OperationStatus.Verifying) state.build = OperationStatus.Built;
                    else state.build = OperationStatus.Canceled;
                    state.upload = OperationStatus.Canceled;
                    state.progress = 0f;
                }
            foreach (var deletion in settings.deletions)
                if (deletion.status == DeletionStatus.Queued || deletion.status == DeletionStatus.Deleting || deletion.status == DeletionStatus.Verifying)
                {
                    if (deletion.status == DeletionStatus.Verifying) deletion.outcomeUncertain = true;
                    deletion.status = DeletionStatus.Canceled;
                    deletion.progress = 0f;
                }
        }

        public static void PauseForSharedFailure(AvatarPresetSettings settings)
        {
            settings.sharedFailurePaused = true;
            settings.sharedFailureMessage = "DEMO SHARED FAILURE: simulated editor pipeline unavailable. All active targets are paused; no SDK or network was contacted.";
        }

        public static void ResumeAfterSharedFailure(AvatarPresetSettings settings) { settings.sharedFailurePaused = false; }

        public static bool HasWork(AvatarPresetSettings settings)
        {
            return settings.platforms.Any(x => x.build == OperationStatus.Queued || x.build == OperationStatus.Building || x.upload == OperationStatus.Queued || x.upload == OperationStatus.Uploading || x.upload == OperationStatus.Verifying) ||
                settings.deletions.Any(x => x.status == DeletionStatus.Queued || x.status == DeletionStatus.Deleting || x.status == DeletionStatus.Verifying);
        }

        public static string RunPlatformKey(PlatformRecord state) { return state.combinationId + "|" + state.platform; }

        public static DemoFreshness Freshness(PlatformRecord state)
        {
            if (state == null) return DemoFreshness.Unknown;
            return state.freshness;
        }

        public static int CountNewLatestSelections(IEnumerable<PlatformRecord> states)
        {
            return states.Count(x => !x.selected && Freshness(x) == DemoFreshness.Latest);
        }

        public static void SetSelections(IEnumerable<PlatformRecord> states, bool selected, bool nonLatestOnly)
        {
            foreach (var state in states)
            {
                if (selected && nonLatestOnly && Freshness(state) == DemoFreshness.Latest) { state.selected = false; state.selectionOverridden = true; continue; }
                state.selected = selected;
                state.selectionOverridden = true;
            }
        }

        public static void MarkConfigurationChanged(AvatarPresetSettings settings)
        {
            foreach (var state in settings.platforms)
            {
                if (state.freshness == DemoFreshness.Latest)
                    state.freshness = DemoFreshness.Changed;
                if (!state.selectionOverridden && state.freshness != DemoFreshness.Latest) state.selected = true;
            }
        }
    }
}
