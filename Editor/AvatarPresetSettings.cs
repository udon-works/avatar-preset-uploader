using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace UdonWorks.AvatarPresetUploader
{
    public enum GroupMode { ChooseOne, MultipleAllowed }
    public enum UploadPlatform { Windows, Android, IOS }
    public enum CombinationDecision { Pending, Enabled, Disabled }
    public enum OperationStatus { NotStarted, Queued, Building, Built, Uploading, Uploaded, BuildFailed, UploadFailed, Canceled, Verifying }
    public enum DemoFreshness { Unknown, New, Update, Latest }
    public enum FilterChoice { Ignore, Include, Exclude }
    public enum CombinationFilterMode { SearchByName, FilterByOptions }
    [Serializable] public sealed class OptionFilterState { public string optionId; public FilterChoice choice; }
    [Serializable] public sealed class GroupMatchState { public string groupId; public bool matchAll; }

    [Serializable] public sealed class PresetOption { public string id = Guid.NewGuid().ToString("N"); public string name = "New option"; public List<string> targetIds = new List<string>(); }
    [Serializable] public sealed class FeatureGroup { public string id = Guid.NewGuid().ToString("N"); public string name = "New group"; public GroupMode mode; public List<PresetOption> options = new List<PresetOption>(); }
    [Serializable] public sealed class ExclusionRule { public string id = Guid.NewGuid().ToString("N"); public string name = "New rule"; public string firstOptionId; public string secondOptionId; }
    [Serializable] public sealed class CombinationRecord
    {
        public string id;
        public List<string> optionIds = new List<string>();
        public CombinationDecision decision = CombinationDecision.Pending;
        public bool recommendedEnabled = true;
        public string nameOverride = "";
        public string historicalName = "";
        public string blueprintId = "";
        public bool wasPresent;
        public bool confirmedBefore;
        public bool lastConfirmedEnabled = true;
    }
    [Serializable] public sealed class PlatformRecord
    {
        public string combinationId;
        public UploadPlatform platform;
        public bool selected;
        public bool selectionOverridden;
        public OperationStatus build = OperationStatus.NotStarted;
        public OperationStatus upload = OperationStatus.NotStarted;
        public string error = "";
        public string rawLog = "";
        public string errorTargetId = "";
        public string attemptId = "";
        public List<DemoAttemptRecord> attempts = new List<DemoAttemptRecord>();
        public bool injectBuildFailure;
        public bool injectUploadFailure;
        public float progress;
        public DemoFreshness freshness = DemoFreshness.Unknown;
    }
    [Serializable] public sealed class DemoAttemptRecord
    {
        public string attemptId;
        public OperationStatus build;
        public OperationStatus upload;
        public string error;
        public string rawLog;
    }
    [Serializable] public sealed class ObsoleteUpload { public string combinationId; public string blueprintId; public string name; public UploadPlatform platform; public string state = "Uploaded (DEMO)"; }

    public sealed class AvatarPresetSettings : ScriptableObject
    {
        public string avatarRootId = "";
        public List<FeatureGroup> groups = new List<FeatureGroup>();
        public List<ExclusionRule> rules = new List<ExclusionRule>();
        public List<CombinationRecord> combinations = new List<CombinationRecord>();
        public List<PlatformRecord> platforms = new List<PlatformRecord>();
        public List<string> runPlatformKeys = new List<string>();
        public List<ObsoleteUpload> obsoleteUploads = new List<ObsoleteUpload>();
        public List<string> expandedFilters = new List<string>();
        public List<OptionFilterState> optionFilters = new List<OptionFilterState>();
        public List<GroupMatchState> groupMatches = new List<GroupMatchState>();
        public CombinationFilterMode filterMode;
        public bool filtersExpanded = true;
        public bool advancedFiltersExpanded;
        public bool advancedMatchingExpanded;
        public bool includePending;
        public bool pendingReviewExpanded = true;
        public bool pendingReviewHadItems;
        public List<string> observedPendingIds = new List<string>();
        public int decisionFilter = -1;
        public int uploadFilter = -1;
        public int pendingHistoryFilter = -1;
        public string selectedCombinationId = "";
        public bool selectionClearedExplicitly;
        public string search = "";
        public string errorCombinationId = "";
        public UploadPlatform errorPlatform;
        public bool showObsolete;
        public bool failNextBuild;
        public bool failNextUpload;
        public bool failNextSharedFailure;
        public bool sharedFailurePaused;
        public string sharedFailureMessage = "";

        public GameObject AvatarRoot { get { return Resolve(avatarRootId); } }
        public static GameObject Resolve(string id) { if (string.IsNullOrEmpty(id)) return null; GlobalObjectId gid; return GlobalObjectId.TryParse(id, out gid) ? GlobalObjectId.GlobalObjectIdentifierToObjectSlow(gid) as GameObject : null; }
        public static string GetObjectId(GameObject value) { return value == null ? "" : GlobalObjectId.GetGlobalObjectIdSlow(value).ToString(); }
        public FeatureGroup FindGroup(string id) { return groups.Find(x => x.id == id); }
        public PresetOption FindOption(string id) { foreach (var g in groups) foreach (var o in g.options) if (o.id == id) return o; return null; }
        public CombinationRecord FindCombination(string id) { return combinations.Find(x => x.id == id); }
        public PlatformRecord FindPlatform(string id, UploadPlatform platform) { return platforms.Find(x => x.combinationId == id && x.platform == platform); }
        public string DisplayName(CombinationRecord c) { if (c == null) return "(missing combination)"; if (!string.IsNullOrWhiteSpace(c.nameOverride)) return c.nameOverride; if (!c.wasPresent && !string.IsNullOrWhiteSpace(c.historicalName)) return c.historicalName; var names = new List<string>(); foreach (var g in groups) foreach (var o in g.options) if (c.optionIds.Contains(o.id)) names.Add(o.name); return names.Count == 0 ? "Base combination" : string.Join(" + ", names.ToArray()); }
        public string FeatureComposition(CombinationRecord c)
        {
            if (c == null) return "Features: unavailable";
            var enabled = new List<string>();
            var disabled = new List<string>();
            foreach (var group in groups.Where(x => x != null))
                foreach (var option in group.options.Where(x => x != null))
                    (c.optionIds.Contains(option.id) ? enabled : disabled).Add(group.name + " / " + option.name);
            return "ON: " + (enabled.Count == 0 ? "none" : string.Join(", ", enabled.ToArray())) + "\nOFF: " + (disabled.Count == 0 ? "none" : string.Join(", ", disabled.ToArray()));
        }
        public void ClearCombinationSelection() { selectedCombinationId = ""; selectionClearedExplicitly = true; }
        public void SelectCombination(string id) { selectedCombinationId = id ?? ""; selectionClearedExplicitly = string.IsNullOrEmpty(selectedCombinationId); }
        public static void ResetNameToAutomatic(CombinationRecord c) { if (c != null) c.nameOverride = ""; }
        public static bool SetPendingRecommendation(CombinationRecord c, bool enabled)
        {
            if (c == null || c.decision != CombinationDecision.Pending) return false;
            c.recommendedEnabled = enabled;
            return true;
        }
        public static readonly UploadPlatform[] AllPlatforms = { UploadPlatform.Windows, UploadPlatform.Android, UploadPlatform.IOS };
        public void EnsurePlatformRecords(string id) { foreach (var p in AllPlatforms) if (FindPlatform(id, p) == null) platforms.Add(new PlatformRecord { combinationId = id, platform = p, selected = true, freshness = DemoFreshness.New }); }
    }
}
