using System;
using System.Collections.Generic;
using System.Linq;

namespace UdonWorks.AvatarPresetUploader
{
    public enum PendingAction { Recommendations, OppositeRecommendations, EnableAll, DisableAll }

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
                    record.historicalName = settings.DisplayName(record);
                    record.wasPresent = false;
                    if (record.decision != CombinationDecision.Pending)
                    {
                        record.confirmedBefore = true;
                        record.lastConfirmedEnabled = record.decision == CombinationDecision.Enabled;
                    }
                    MoveUploadsToObsolete(settings, record);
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
                        blueprintId = "DEMO-" + id.Substring(5, Math.Min(8, id.Length - 5))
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
            }
            var selected = settings.FindCombination(settings.selectedCombinationId);
            if (selected == null || !selected.wasPresent) settings.selectedCombinationId = settings.combinations.FirstOrDefault(x => x.wasPresent)?.id ?? "";
            SyncObsoleteUploads(settings);
        }

        public static void SyncObsoleteUploads(AvatarPresetSettings settings)
        {
            settings.obsoleteUploads.RemoveAll(x =>
            {
                var combination = settings.FindCombination(x.combinationId);
                return combination != null && combination.wasPresent && combination.decision == CombinationDecision.Enabled;
            });
            foreach (var record in settings.combinations.Where(x => !x.wasPresent || x.decision == CombinationDecision.Disabled))
                MoveUploadsToObsolete(settings, record);
        }

        private static void MoveUploadsToObsolete(AvatarPresetSettings settings, CombinationRecord record)
        {
            foreach (var state in settings.platforms.Where(x => x.combinationId == record.id && x.upload == OperationStatus.Uploaded))
                if (!settings.obsoleteUploads.Any(x => x.combinationId == record.id && x.platform == state.platform && x.blueprintId == record.blueprintId))
                    settings.obsoleteUploads.Add(new ObsoleteUpload { combinationId = record.id, platform = state.platform, blueprintId = record.blueprintId, name = settings.DisplayName(record) });
        }
    }

    public static class DemoPipeline
    {
        public static void ConfirmPending(IEnumerable<CombinationRecord> combinations, PendingAction action)
        {
            foreach (var combination in combinations.Where(x => x.decision == CombinationDecision.Pending))
            {
                bool enabled = action == PendingAction.Recommendations ? combination.recommendedEnabled :
                    action == PendingAction.OppositeRecommendations ? !combination.recommendedEnabled : action == PendingAction.EnableAll;
                combination.decision = enabled ? CombinationDecision.Enabled : CombinationDecision.Disabled;
                combination.lastConfirmedEnabled = enabled;
            }
        }

        public static void RecoverInterrupted(AvatarPresetSettings settings)
        {
            foreach (var state in settings.platforms)
            {
                if (state.build == OperationStatus.Building) state.build = OperationStatus.Queued;
                if (state.upload == OperationStatus.Uploading) state.upload = OperationStatus.Queued;
            }
        }

        public static void Queue(AvatarPresetSettings settings, CombinationRecord combination)
        {
            if (combination == null || !combination.wasPresent || combination.decision != CombinationDecision.Enabled) return;
            foreach (var state in settings.platforms.Where(x => x.combinationId == combination.id && x.selected))
            {
                if (state.upload == OperationStatus.Uploaded) continue;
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
            }
        }

        public static void Tick(AvatarPresetSettings settings, float delta)
        {
            foreach (var state in settings.platforms)
            {
                if (state.upload == OperationStatus.Verifying) { state.upload = OperationStatus.Uploaded; state.selected = false; continue; }
                if (state.build == OperationStatus.Queued) state.build = OperationStatus.Building;
                if (state.build == OperationStatus.Building)
                {
                    state.progress += delta * .24f;
                    if (state.progress >= .5f)
                    {
                        if (state.injectBuildFailure)
                        {
                            state.build = OperationStatus.BuildFailed;
                            SetError(state, "DEMO BUILD FAILURE: simulated avatar validation rejected a sample target.", "Build stage", "No SDK was called.");
                        }
                        else { state.build = OperationStatus.Built; state.progress = 0f; state.upload = OperationStatus.Queued; }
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
                            SetError(state, "DEMO UPLOAD FAILURE: simulated service did not accept the artifact.", "Upload stage", "No network request was made.");
                        }
                        else { state.upload = OperationStatus.Verifying; state.progress = 1f; }
                    }
                }
            }
        }

        private static void SetError(PlatformRecord state, string message, string stage, string lastLine)
        {
            state.error = message;
            state.rawLog = "[DEMO] " + stage + Environment.NewLine + "[DEMO] Injected failure for " + state.platform + Environment.NewLine + lastLine;
        }

        public static void Cancel(AvatarPresetSettings settings)
        {
            foreach (var state in settings.platforms)
                if (state.build == OperationStatus.Queued || state.build == OperationStatus.Building || state.upload == OperationStatus.Queued || state.upload == OperationStatus.Uploading)
                {
                    if (state.upload == OperationStatus.Uploading || state.upload == OperationStatus.Queued) state.build = OperationStatus.Built;
                    else state.build = OperationStatus.Canceled;
                    state.upload = OperationStatus.Canceled;
                    state.progress = 0f;
                }
        }

        public static bool HasWork(AvatarPresetSettings settings)
        {
            return settings.platforms.Any(x => x.build == OperationStatus.Queued || x.build == OperationStatus.Building || x.upload == OperationStatus.Queued || x.upload == OperationStatus.Uploading || x.upload == OperationStatus.Verifying);
        }
    }
}
