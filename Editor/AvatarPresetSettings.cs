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
    public enum DemoFreshness { Unknown = 0, New = 1, Changed = 2, Latest = 3 }
    public enum DeletionStatus { NotStarted, Queued, Deleting, Verifying, Deleted, DeleteFailed, Canceled }
    public enum DeletionReason { Disabled, CombinationRemoved }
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
        public List<string> blueprintHistory = new List<string>();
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
        public bool outcomeUncertain;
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
    [Serializable] public sealed class DeletionRecord
    {
        public string combinationId;
        public string blueprintId;
        public string historicalName;
        public DeletionReason reason;
        public bool selected;
        public bool selectionOverridden;
        public DeletionStatus status;
        public string attemptId = "";
        public string error = "";
        public string rawLog = "";
        public float progress;
        public bool injectFailure;
        public bool outcomeUncertain;
        public List<DeletionAttemptRecord> attempts = new List<DeletionAttemptRecord>();
    }
    [Serializable] public sealed class DeletionAttemptRecord
    {
        public string attemptId;
        public DeletionStatus status;
        public string error;
        public string rawLog;
    }
    [Serializable] public sealed class ObsoleteUpload { public string combinationId; public string blueprintId; public string name; public UploadPlatform platform; public string state = "Uploaded (DEMO)"; }

    public sealed class AvatarPresetSettings : ScriptableObject
    {
        [NonSerialized] TransientObjectReferenceState transientReferences;
        public string avatarRootId = "";
        public List<FeatureGroup> groups = new List<FeatureGroup>();
        public List<ExclusionRule> rules = new List<ExclusionRule>();
        public List<CombinationRecord> combinations = new List<CombinationRecord>();
        public List<PlatformRecord> platforms = new List<PlatformRecord>();
        public List<string> runPlatformKeys = new List<string>();
        public List<DeletionRecord> deletions = new List<DeletionRecord>();
        public List<string> runDeletionKeys = new List<string>();
        public List<string> runRowKeys = new List<string>();
        public bool showRunResults;
        // Read only by the one-time projection migration; new state is stored in deletions.
        public List<ObsoleteUpload> obsoleteUploads = new List<ObsoleteUpload>();
        public List<string> expandedFilters = new List<string>();
        public List<OptionFilterState> optionFilters = new List<OptionFilterState>();
        public List<GroupMatchState> groupMatches = new List<GroupMatchState>();
        public CombinationFilterMode filterMode;
        public bool filtersExpanded = true;
        public float filterPanePreferredWidthRatio = .24f;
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
        public string errorBlueprintId = "";
        public UploadPlatform errorPlatform;
        public bool errorIsDeletion;
        public float errorDetailHeight = 210f;
        public bool failNextBuild;
        public bool failNextUpload;
        public bool failNextDelete;
        public bool failNextSharedFailure;
        public bool sharedFailurePaused;
        public string sharedFailureMessage = "";

        public GameObject AvatarRoot { get { GameObject transient; return TryGetTransient("avatar", out transient) && transient != null ? transient : Resolve(avatarRootId); } }
        public static GameObject Resolve(string id) { if (string.IsNullOrEmpty(id)) return null; GlobalObjectId gid; return GlobalObjectId.TryParse(id, out gid) ? GlobalObjectId.GlobalObjectIdentifierToObjectSlow(gid) as GameObject : null; }
        public static string GetObjectId(GameObject value)
        {
            string id;
            return TryGetPersistentObjectId(value, out id, out _) ? id : "";
        }
        internal static bool TryGetPersistentObjectId(GameObject value, out string id, out string reason)
        {
            id = "";
            reason = "";
            if (value == null) return true;
            if (!EditorUtility.IsPersistent(value) && value.scene.IsValid() && value.scene.isLoaded && string.IsNullOrEmpty(value.scene.path))
            {
                reason = "This object is in an unsaved scene and is session-only until that scene is saved.";
                return false;
            }
            if (!EditorUtility.IsPersistent(value) && (!value.scene.IsValid() || !value.scene.isLoaded))
            {
                reason = "This object is not a saved asset or an object in a loaded scene.";
                return false;
            }
            var globalId = GlobalObjectId.GetGlobalObjectIdSlow(value);
            string candidate = globalId.ToString();
            if (string.IsNullOrEmpty(candidate) || Resolve(candidate) != value)
            {
                reason = "Unity could not resolve this object back to the selected saved object.";
                return false;
            }
            id = candidate;
            return true;
        }

        internal bool SetAvatarRoot(GameObject value, out string reason)
        {
            if (!CanReferenceObject(value, out reason)) return false;
            if (value == null)
            {
                avatarRootId = "";
                SetTransient("avatar", null, "Clear source avatar");
                reason = "";
                return true;
            }
            string id;
            if (TryGetPersistentObjectId(value, out id, out reason))
            {
                avatarRootId = id;
                SetTransient("avatar", null, "Set source avatar");
                return true;
            }
            if (IsValidUnsavedSceneObject(value))
            {
                SetTransient("avatar", value, "Set session-only source avatar");
                return true;
            }
            return false;
        }

        internal GameObject GetOptionTarget(PresetOption option, int index)
        {
            if (option == null || index < 0 || index >= option.targetIds.Count) return null;
            GameObject transient;
            return TryGetTransient(TargetKey(option.id, index), out transient) && transient != null
                ? transient : Resolve(option.targetIds[index]);
        }

        internal bool HasTransientOptionTarget(PresetOption option, int index)
        {
            GameObject ignored;
            return option != null && TryGetTransient(TargetKey(option.id, index), out ignored);
        }

        internal bool HasTransientAvatarRoot { get { GameObject ignored; return TryGetTransient("avatar", out ignored); } }
        internal bool HasLostTransientAvatarRoot { get { GameObject value; return TryGetTransient("avatar", out value) && value == null; } }
        internal bool HasLostTransientOptionTarget(PresetOption option, int index)
        {
            GameObject value;
            return HasTransientOptionTarget(option, index) && TryGetTransient(TargetKey(option.id, index), out value) && value == null;
        }

        internal static string ObjectIdentity(GameObject value)
        {
            if (value == null) return "none";
            string id, reason;
            return TryGetPersistentObjectId(value, out id, out reason) ? id : "session:" + value.GetInstanceID();
        }

        internal bool SetOptionTarget(PresetOption option, int index, GameObject value, out string reason)
        {
            if (option == null || index < 0 || index >= option.targetIds.Count)
            {
                reason = "The target row no longer exists. Reopen the row and select the object again.";
                return false;
            }
            if (!CanReferenceObject(value, out reason)) return false;
            string key = TargetKey(option.id, index);
            if (value == null)
            {
                option.targetIds[index] = "";
                SetTransient(key, null, "Clear option target");
                reason = "";
                return true;
            }
            string id;
            if (TryGetPersistentObjectId(value, out id, out reason))
            {
                option.targetIds[index] = id;
                SetTransient(key, null, "Set option target");
                return true;
            }
            if (IsValidUnsavedSceneObject(value))
            {
                SetTransient(key, value, "Set session-only option target");
                return true;
            }
            return false;
        }

        internal bool CanSetOptionTarget(PresetOption option, int index, GameObject value, out string reason)
        {
            if (option == null || index < 0 || index >= option.targetIds.Count)
            {
                reason = "The target row no longer exists. Reopen the row and select the object again.";
                return false;
            }
            return CanReferenceObject(value, out reason);
        }

        internal static bool CanReferenceObject(GameObject value, out string reason)
        {
            if (value == null) { reason = ""; return true; }
            string id;
            if (TryGetPersistentObjectId(value, out id, out reason)) return true;
            if (IsValidUnsavedSceneObject(value)) return true;
            return false;
        }

        internal bool HasUnresolvedAvatarRoot { get { GameObject value; return !TryGetTransient("avatar", out value) && !string.IsNullOrEmpty(avatarRootId) && Resolve(avatarRootId) == null; } }
        internal bool HasUnresolvedOptionTarget(PresetOption option, int index)
        {
            if (option == null || index < 0 || index >= option.targetIds.Count) return false;
            GameObject value;
            return !TryGetTransient(TargetKey(option.id, index), out value) && !string.IsNullOrEmpty(option.targetIds[index]) && Resolve(option.targetIds[index]) == null;
        }

        internal string GetOptionTargetIdentity(PresetOption option, int index)
        {
            GameObject transient;
            if (option != null && TryGetTransient(TargetKey(option.id, index), out transient))
                return transient == null ? "session-lost:" + option.id + ":" + index : "session:" + transient.GetInstanceID();
            return option == null || index < 0 || index >= option.targetIds.Count ? "" : option.targetIds[index];
        }

        internal bool PromoteSceneReferences(UnityEngine.SceneManagement.Scene savedScene)
        {
            if (transientReferences == null) return false;
            bool promoted = false;
            foreach (var entry in new List<TransientObjectReference>(transientReferences.References))
            {
                if (entry.value == null || !entry.value.scene.IsValid() || entry.value.scene != savedScene) continue;
                string id, reason;
                if (!TryGetPersistentObjectId(entry.value, out id, out reason)) continue;
                if (entry.key == "avatar") avatarRootId = id;
                else if (entry.key.StartsWith("target:", StringComparison.Ordinal))
                {
                    string[] parts = entry.key.Split(':');
                    int index;
                    var option = parts.Length == 3 ? FindOption(parts[1]) : null;
                    if (option == null || !int.TryParse(parts[2], out index) || index < 0 || index >= option.targetIds.Count) continue;
                    option.targetIds[index] = id;
                }
                else continue;
                promoted = true;
            }
            if (promoted)
            {
                Undo.RecordObject(transientReferences, "Promote saved scene references");
                foreach (var entry in new List<TransientObjectReference>(transientReferences.References))
                    if (entry.value != null && entry.value.scene.IsValid() && entry.value.scene == savedScene)
                        transientReferences.Remove(entry.key);
                EditorUtility.SetDirty(transientReferences);
            }
            return promoted;
        }

        internal bool HasPromotableSceneReferences(UnityEngine.SceneManagement.Scene scene)
        {
            if (transientReferences == null) return false;
            foreach (var entry in transientReferences.References)
            {
                if (entry.value == null || !entry.value.scene.IsValid() || entry.value.scene != scene) continue;
                string id, reason;
                if (TryGetPersistentObjectId(entry.value, out id, out reason)) return true;
            }
            return false;
        }

        internal bool PromoteAvailableSceneReferences()
        {
            if (transientReferences == null) return false;
            var scenes = transientReferences.References.Where(entry => entry.value != null && entry.value.scene.IsValid())
                .Select(entry => entry.value.scene).Distinct().ToArray();
            bool changed = false;
            foreach (var scene in scenes)
            {
                if (!HasPromotableSceneReferences(scene)) continue;
                Undo.RecordObject(this, "Promote saved scene references");
                changed |= PromoteSceneReferences(scene);
            }
            return changed;
        }

        internal void RemoveOptionTarget(PresetOption option, int index)
        {
            if (option == null || index < 0 || index >= option.targetIds.Count) return;
            string optionId = option.id;
            SetTransient(TargetKey(optionId, index), null, "Remove option target");
            var shifted = new List<TransientObjectReference>();
            if (transientReferences != null)
                foreach (var entry in transientReferences.References)
                    if (entry.key.StartsWith("target:" + optionId + ":", StringComparison.Ordinal)) shifted.Add(entry);
            foreach (var entry in shifted)
            {
                int oldIndex;
                if (!int.TryParse(entry.key.Substring(entry.key.LastIndexOf(':') + 1), out oldIndex) || oldIndex <= index) continue;
                SetTransient(entry.key, null, "Remove option target");
                SetTransient(TargetKey(optionId, oldIndex - 1), entry.value, "Remove option target");
            }
            option.targetIds.RemoveAt(index);
        }

        internal void PruneTransientReferences()
        {
            if (transientReferences == null) return;
            var valid = new HashSet<string> { "avatar" };
            foreach (var option in groups.SelectMany(group => group.options))
                for (int index = 0; index < option.targetIds.Count; index++) valid.Add(TargetKey(option.id, index));
            foreach (var entry in new List<TransientObjectReference>(transientReferences.References))
                if (!valid.Contains(entry.key)) SetTransient(entry.key, null, "Remove stale transient reference");
        }

        private static bool IsValidUnsavedSceneObject(GameObject value)
        {
            return value != null && !EditorUtility.IsPersistent(value) && value.scene.IsValid() && value.scene.isLoaded;
        }

        private bool TryGetTransient(string key, out GameObject value)
        {
            value = null;
            return transientReferences != null && transientReferences.TryGet(key, out value);
        }

        private void SetTransient(string key, GameObject value, string label)
        {
            if (transientReferences == null)
            {
                if (value == null) return;
                transientReferences = CreateInstance<TransientObjectReferenceState>();
                transientReferences.hideFlags = HideFlags.HideAndDontSave;
            }
            Undo.RecordObject(transientReferences, label);
            if (value == null) transientReferences.Remove(key); else transientReferences.Set(key, value);
            EditorUtility.SetDirty(transientReferences);
        }

        private static string TargetKey(string optionId, int index) { return "target:" + optionId + ":" + index; }

        void OnDestroy()
        {
            if (transientReferences != null) DestroyImmediate(transientReferences);
            transientReferences = null;
        }

        public FeatureGroup FindGroup(string id) { return groups.Find(x => x.id == id); }
        public PresetOption FindOption(string id) { foreach (var g in groups) foreach (var o in g.options) if (o.id == id) return o; return null; }
        public CombinationRecord FindCombination(string id) { return combinations.Find(x => x.id == id); }
        public PlatformRecord FindPlatform(string id, UploadPlatform platform) { return platforms.Find(x => x.combinationId == id && x.platform == platform); }
        public DeletionRecord FindDeletion(string combinationId, string blueprintId) => deletions.Find(x => x.combinationId == combinationId && x.blueprintId == blueprintId);
        public DeletionRecord FindDeletionByKey(string key) => deletions.Find(x => DeletionKey(x.combinationId, x.blueprintId) == key);
        public static string DeletionKey(string combinationId, string blueprintId) => (combinationId ?? "") + "\u001f" + (blueprintId ?? "");
        public string DisplayName(CombinationRecord c) { if (c == null) return "(missing combination)"; if (!string.IsNullOrWhiteSpace(c.nameOverride)) return c.nameOverride; if (!c.wasPresent && !string.IsNullOrWhiteSpace(c.historicalName)) return c.historicalName; var names = new List<string>(); foreach (var g in groups) foreach (var o in g.options) if (c.optionIds.Contains(o.id)) names.Add(o.name); return names.Count == 0 ? "None" : string.Join(" + ", names.ToArray()); }
        public static bool IsAutomaticEmptyCombinationName(CombinationRecord c) => c != null && string.IsNullOrWhiteSpace(c.nameOverride) && c.optionIds != null && c.optionIds.Count == 0;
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
        public DeletionRecord EnsureDeletionRecord(string combinationId, string blueprintId, string name, DeletionReason reason)
        {
            var record = FindDeletion(combinationId, blueprintId);
            if (record == null)
            {
                record = new DeletionRecord
                {
                    combinationId = combinationId,
                    blueprintId = blueprintId,
                    historicalName = name ?? "",
                    reason = reason,
                    selected = reason == DeletionReason.Disabled
                };
                deletions.Add(record);
            }
            else
            {
                record.historicalName = string.IsNullOrEmpty(name) ? record.historicalName : name;
                if (record.reason != reason && !record.selectionOverridden && record.status == DeletionStatus.NotStarted)
                    record.selected = reason == DeletionReason.Disabled;
                record.reason = reason;
            }
            return record;
        }
    }
}
