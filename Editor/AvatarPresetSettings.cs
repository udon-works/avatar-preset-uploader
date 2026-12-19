using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace UdonWorks.AvatarPresetUploader
{
    public enum GroupMode { AlwaysIncluded, ChooseOne, MultipleAllowed }
    public enum UploadPlatform { PC, Android }

    [Serializable]
    public sealed class PresetOption
    {
        public string id = Guid.NewGuid().ToString("N");
        public string name = "New option";
        public List<string> targetIds = new List<string>();
    }

    [Serializable]
    public sealed class FeatureGroup
    {
        public string id = Guid.NewGuid().ToString("N");
        public string name = "New group";
        public GroupMode mode;
        public List<PresetOption> options = new List<PresetOption>();
    }

    [Serializable]
    public sealed class ExclusionRule
    {
        public string id = Guid.NewGuid().ToString("N");
        public string name = "New rule";
        public string firstOptionId;
        public string secondOptionId;
    }

    [Serializable]
    public sealed class AvatarPreset
    {
        public string id = Guid.NewGuid().ToString("N");
        public string name = "New preset";
        public List<string> selectedOptionIds = new List<string>();
        public bool includeInUpload;
        public string blueprintId = "";
        public string uploadStatus = "Not queued";
    }

    [Serializable]
    public sealed class UploadQueueItem
    {
        public string presetId;
        public UploadPlatform platform;
        public string status;
        public string blueprintId;
    }

    public sealed class AvatarPresetSettings : ScriptableObject
    {
        public string avatarRootId = "";
        public List<FeatureGroup> groups = new List<FeatureGroup>();
        public List<ExclusionRule> rules = new List<ExclusionRule>();
        public List<AvatarPreset> presets = new List<AvatarPreset>();
        public List<UploadQueueItem> queue = new List<UploadQueueItem>();
        public string selectedPresetId = "";
        public UploadPlatform uploadPlatform;

        public GameObject AvatarRoot { get { return Resolve(avatarRootId); } }

        public static GameObject Resolve(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            GlobalObjectId globalId;
            if (!GlobalObjectId.TryParse(id, out globalId)) return null;
            return GlobalObjectId.GlobalObjectIdentifierToObjectSlow(globalId) as GameObject;
        }

        public static string GetObjectId(GameObject value)
        {
            return value == null ? "" : GlobalObjectId.GetGlobalObjectIdSlow(value).ToString();
        }

        public FeatureGroup FindGroup(string id) { return groups.Find(x => x.id == id); }
        public PresetOption FindOption(string id)
        {
            foreach (var group in groups)
                foreach (var option in group.options)
                    if (option.id == id) return option;
            return null;
        }
        public AvatarPreset FindPreset(string id) { return presets.Find(x => x.id == id); }

        public void SeedIfEmpty()
        {
            if (groups.Count != 0 || presets.Count != 0) return;
            var required = new FeatureGroup { name = "Essentials", mode = GroupMode.AlwaysIncluded };
            required.options.Add(new PresetOption { name = "Base outfit" });
            var style = new FeatureGroup { name = "Style", mode = GroupMode.ChooseOne };
            style.options.Add(new PresetOption { name = "Casual" });
            style.options.Add(new PresetOption { name = "Formal" });
            var accessories = new FeatureGroup { name = "Accessories", mode = GroupMode.MultipleAllowed };
            accessories.options.Add(new PresetOption { name = "Hat" });
            accessories.options.Add(new PresetOption { name = "Glasses" });
            groups.Add(required);
            groups.Add(style);
            groups.Add(accessories);
            var sample = new AvatarPreset { name = "Everyday" };
            sample.selectedOptionIds.Add(style.options[0].id);
            presets.Add(sample);
            selectedPresetId = sample.id;
        }
    }

    public static class PresetValidator
    {
        public static List<string> Validate(AvatarPreset preset, AvatarPresetSettings settings)
        {
            var errors = new List<string>();
            if (preset == null) { errors.Add("Select a preset."); return errors; }
            if (settings.AvatarRoot == null) errors.Add("Choose an avatar root before previewing or queuing.");
            foreach (var group in settings.groups)
            {
                int selected = 0;
                foreach (var option in group.options)
                    if (IsSelected(preset, settings, option.id)) selected++;
                if (group.mode == GroupMode.ChooseOne && selected > 1)
                    errors.Add(group.name + " allows at most one option.");
            }
            foreach (var rule in settings.rules)
                if (rule.firstOptionId != rule.secondOptionId && IsSelected(preset, settings, rule.firstOptionId) && IsSelected(preset, settings, rule.secondOptionId))
                    errors.Add("Mutual exclusion: " + rule.name + ".");
            if (string.IsNullOrWhiteSpace(preset.name)) errors.Add("Preset name cannot be empty.");
            else
                foreach (var other in settings.presets)
                    if (other != preset && string.Equals(preset.name.Trim(), other.name == null ? "" : other.name.Trim(), StringComparison.OrdinalIgnoreCase))
                    { errors.Add("Preset names must be unique: " + preset.name.Trim() + "."); break; }
            foreach (var group in settings.groups)
                foreach (var option in group.options)
                    if (IsSelected(preset, settings, option.id))
                    {
                        if (option.targetIds.Count == 0)
                            errors.Add(option.name + " has no inclusion targets.");
                        foreach (var id in option.targetIds)
                        {
                            if (string.IsNullOrEmpty(id))
                            {
                                errors.Add(option.name + " has an unassigned inclusion target.");
                                continue;
                            }
                            var target = AvatarPresetSettings.Resolve(id);
                            if (target == null)
                                errors.Add(option.name + " has a missing inclusion target.");
                            else if (target != null && settings.AvatarRoot != null && target != settings.AvatarRoot && !target.transform.IsChildOf(settings.AvatarRoot.transform))
                                errors.Add(target.name + " is outside the selected avatar root.");
                        }
                    }
            return errors;
        }

        private static bool IsSelected(AvatarPreset preset, AvatarPresetSettings settings, string optionId)
        {
            var option = settings.FindOption(optionId);
            if (option == null) return false;
            foreach (var group in settings.groups)
                if (group.options.Contains(option) && group.mode == GroupMode.AlwaysIncluded) return true;
            return preset.selectedOptionIds.Contains(optionId);
        }

        public static List<string> ValidatePresetNames(AvatarPresetSettings settings)
        {
            var errors = new List<string>();
            for (int i = 0; i < settings.presets.Count; i++)
            {
                var name = settings.presets[i].name == null ? "" : settings.presets[i].name.Trim();
                if (name.Length == 0) errors.Add("Preset " + (i + 1) + " needs a name.");
                for (int j = i + 1; j < settings.presets.Count; j++)
                    if (name.Length > 0 && string.Equals(name, settings.presets[j].name == null ? "" : settings.presets[j].name.Trim(), StringComparison.OrdinalIgnoreCase))
                        errors.Add("Preset names must be unique: " + name + ".");
            }
            return errors;
        }
    }
}
