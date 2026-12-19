using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace UdonWorks.AvatarPresetUploader
{
    public sealed class AvatarPresetUploaderWindow : EditorWindow
    {
        private const string SettingsPath = "Assets/AvatarPresetUploader/AvatarPresetUploaderSettings.asset";
        private AvatarPresetSettings settings;
        private Vector2 scroll;
        private int tab;
        private bool explicitSettingsChange;
        private bool savePending;
        private bool saveUpdateRegistered;
        private double saveNotBefore;
        private static readonly string[] Tabs = { "Configure", "Presets", "Preview", "Publish (DEMO)" };

        [MenuItem("Tools/Udon Works/Avatar Preset Uploader")]
        public static void Open()
        {
            var window = GetWindow<AvatarPresetUploaderWindow>();
            window.titleContent = new GUIContent("Preset Uploader");
            window.minSize = new Vector2(520, 440);
        }

        private void OnEnable()
        {
            settings = LoadOrCreateSettings();
            Undo.undoRedoPerformed += OnUndoRedo;
        }

        private void OnUndoRedo()
        {
            if (settings != null) { EditorUtility.SetDirty(settings); ScheduleSave(); }
            Repaint();
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= OnUndoRedo;
            FlushPendingSave();
        }

        private static AvatarPresetSettings LoadOrCreateSettings()
        {
            var value = AssetDatabase.LoadAssetAtPath<AvatarPresetSettings>(SettingsPath);
            if (value != null) return value;
            if (!AssetDatabase.IsValidFolder("Assets/AvatarPresetUploader"))
                AssetDatabase.CreateFolder("Assets", "AvatarPresetUploader");
            value = CreateInstance<AvatarPresetSettings>();
            value.SeedIfEmpty();
            AssetDatabase.CreateAsset(value, SettingsPath);
            AssetDatabase.SaveAssets();
            return value;
        }

        private void Save(string label)
        {
            Undo.SetCurrentGroupName(label);
            explicitSettingsChange = true;
            Repaint();
        }

        private void ScheduleSave()
        {
            savePending = true;
            saveNotBefore = EditorApplication.timeSinceStartup + 0.5d;
            if (saveUpdateRegistered) return;
            EditorApplication.update += SaveWhenIdle;
            saveUpdateRegistered = true;
        }

        private void SaveWhenIdle()
        {
            if (!savePending || EditorApplication.timeSinceStartup < saveNotBefore) return;
            EditorApplication.update -= SaveWhenIdle;
            saveUpdateRegistered = false;
            savePending = false;
            AssetDatabase.SaveAssets();
        }

        private void FlushPendingSave()
        {
            if (saveUpdateRegistered)
            {
                EditorApplication.update -= SaveWhenIdle;
                saveUpdateRegistered = false;
            }
            if (!savePending) return;
            savePending = false;
            AssetDatabase.SaveAssets();
        }

        internal static bool IsUndoInputEvent(EventType eventType)
        {
            return eventType == EventType.MouseDown || eventType == EventType.MouseUp ||
                   eventType == EventType.KeyDown || eventType == EventType.KeyUp ||
                   eventType == EventType.DragPerform || eventType == EventType.ExecuteCommand;
        }

        private void OnGUI()
        {
            if (settings == null) settings = LoadOrCreateSettings();
            explicitSettingsChange = false;
            if (IsUndoInputEvent(Event.current.type))
                Undo.RecordObject(settings, "Edit avatar preset settings");
            EditorGUI.BeginChangeCheck();
            EditorGUILayout.LabelField("Avatar Preset Uploader", EditorStyles.largeLabel);
            EditorGUILayout.HelpBox("Configuration is saved in this project's Assets folder. Preview and upload actions are simulations; source objects are never changed and no network request is made.", MessageType.Info);
            tab = GUILayout.Toolbar(tab, Tabs);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.Space(8);
            if (tab == 0) DrawConfigure();
            else if (tab == 1) DrawPresets();
            else if (tab == 2) DrawPreview();
            else DrawPublish();
            EditorGUILayout.EndScrollView();
            if (EditorGUI.EndChangeCheck() || explicitSettingsChange)
            {
                EditorUtility.SetDirty(settings);
                ScheduleSave();
            }
        }

        private void DrawConfigure()
        {
            EditorGUILayout.LabelField("Avatar", EditorStyles.boldLabel);
            var current = settings.AvatarRoot;
            var selected = (GameObject)EditorGUILayout.ObjectField("Avatar root", current, typeof(GameObject), true);
            if (selected != current) { settings.avatarRootId = AvatarPresetSettings.GetObjectId(selected); Save("Choose avatar root"); }
            if (settings.AvatarRoot == null) EditorGUILayout.HelpBox("Choose a scene object or prefab root to enable preview and demo queue validation.", MessageType.Warning);

            SectionHeader("Feature groups", "Always included groups contribute all their targets. Choose one allows zero or one option; Multiple allows any combination.");
            for (int gi = 0; gi < settings.groups.Count; gi++)
            {
                var group = settings.groups[gi];
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.BeginHorizontal();
                group.name = EditorGUILayout.TextField(group.name);
                group.mode = (GroupMode)EditorGUILayout.EnumPopup(group.mode, GUILayout.Width(155));
                if (GUILayout.Button("Remove", GUILayout.Width(64)) && EditorUtility.DisplayDialog("Remove group?", "Remove '" + group.name + "', its options, preset choices and related rules?", "Remove", "Cancel"))
                { RemoveGroup(group); Save("Remove feature group"); EditorGUILayout.EndHorizontal(); EditorGUILayout.EndVertical(); break; }
                EditorGUILayout.EndHorizontal();
                if (string.IsNullOrWhiteSpace(group.name)) EditorGUILayout.HelpBox("Group name cannot be empty.", MessageType.Error);
                for (int oi = 0; oi < group.options.Count; oi++)
                {
                    var option = group.options[oi];
                    EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                    EditorGUILayout.BeginHorizontal();
                    option.name = EditorGUILayout.TextField("Option", option.name);
                    if (GUILayout.Button("Remove option", GUILayout.Width(100)) && EditorUtility.DisplayDialog("Remove option?", "Remove '" + option.name + "' from all presets and rules?", "Remove", "Cancel"))
                    { RemoveOption(option.id); Save("Remove option"); EditorGUILayout.EndHorizontal(); EditorGUILayout.EndVertical(); break; }
                    EditorGUILayout.EndHorizontal();
                    if (string.IsNullOrWhiteSpace(option.name)) EditorGUILayout.HelpBox("Option name cannot be empty.", MessageType.Error);
                    int removeTarget = -1;
                    for (int ti = 0; ti < option.targetIds.Count; ti++)
                    {
                        var target = AvatarPresetSettings.Resolve(option.targetIds[ti]);
                        EditorGUILayout.BeginHorizontal();
                        EditorGUILayout.LabelField("Include target", GUILayout.Width(95));
                        var next = (GameObject)EditorGUILayout.ObjectField(target, typeof(GameObject), true);
                        if (next != target) option.targetIds[ti] = AvatarPresetSettings.GetObjectId(next);
                        if (GUILayout.Button("Remove target", GUILayout.Width(90)) && EditorUtility.DisplayDialog("Remove inclusion target?", "Remove this target from '" + option.name + "'?", "Remove", "Cancel")) removeTarget = ti;
                        EditorGUILayout.EndHorizontal();
                    }
                    if (removeTarget >= 0)
                    {
                        option.targetIds.RemoveAt(removeTarget);
                        Save("Remove inclusion target");
                    }
                    if (GUILayout.Button("Add inclusion target"))
                    {
                        option.targetIds.Add("");
                        Save("Add inclusion target");
                    }
                    EditorGUILayout.EndVertical();
                }
                if (GUILayout.Button("Add option"))
                {
                    group.options.Add(new PresetOption());
                    Save("Add feature option");
                }
                EditorGUILayout.EndVertical();
            }
            if (GUILayout.Button("Add feature group"))
            {
                settings.groups.Add(new FeatureGroup());
                Save("Add feature group");
            }

            SectionHeader("Mutual-exclusion rules", "A preset cannot include both options named by a rule.");
            var optionNames = GetOptionLabels(out var optionIds);
            var ruleOptionNames = new string[optionNames.Length + 1];
            ruleOptionNames[0] = "(Choose an option)";
            Array.Copy(optionNames, 0, ruleOptionNames, 1, optionNames.Length);
            for (int ri = 0; ri < settings.rules.Count; ri++)
            {
                var rule = settings.rules[ri];
                EditorGUILayout.BeginHorizontal(EditorStyles.helpBox);
                rule.name = EditorGUILayout.TextField(rule.name, GUILayout.MinWidth(80));
                if (optionNames.Length > 0)
                {
                    int first = optionIds.IndexOf(rule.firstOptionId);
                    int second = optionIds.IndexOf(rule.secondOptionId);
                    int nextFirst = EditorGUILayout.Popup(first < 0 ? 0 : first + 1, ruleOptionNames);
                    int nextSecond = EditorGUILayout.Popup(second < 0 ? 0 : second + 1, ruleOptionNames);
                    if (nextFirst > 0) rule.firstOptionId = optionIds[nextFirst - 1];
                    if (nextSecond > 0) rule.secondOptionId = optionIds[nextSecond - 1];
                }
                else EditorGUILayout.LabelField("Add options before creating rules.");
                bool removeRule = GUILayout.Button("Remove", GUILayout.Width(60)) && EditorUtility.DisplayDialog("Remove exclusion rule?", "Remove '" + rule.name + "'?", "Remove", "Cancel");
                EditorGUILayout.EndHorizontal();
                if (removeRule)
                {
                    settings.rules.RemoveAt(ri);
                    Save("Remove exclusion rule");
                    ri--;
                    continue;
                }
                if (string.IsNullOrEmpty(rule.firstOptionId) || string.IsNullOrEmpty(rule.secondOptionId))
                    EditorGUILayout.HelpBox("Choose two options to complete this rule.", MessageType.Warning);
                else if (optionNames.Length > 0 && rule.firstOptionId == rule.secondOptionId)
                    EditorGUILayout.HelpBox("Choose two different options for this rule.", MessageType.Warning);
                if (string.IsNullOrWhiteSpace(rule.name)) EditorGUILayout.HelpBox("Rule name cannot be empty.", MessageType.Error);
            }
            using (new EditorGUI.DisabledScope(optionNames.Length < 2))
                if (GUILayout.Button("Add mutual-exclusion rule"))
                {
                    settings.rules.Add(new ExclusionRule { name = "New rule", firstOptionId = optionIds[0], secondOptionId = optionIds[1] });
                    Save("Add exclusion rule");
                }
        }

        private void DrawPresets()
        {
            SectionHeader("Presets", "Each preset stores its option choices, upload selection and demo Blueprint ID.");
            var names = new string[settings.presets.Count];
            for (int i = 0; i < names.Length; i++) names[i] = string.IsNullOrWhiteSpace(settings.presets[i].name) ? "(unnamed)" : settings.presets[i].name;
            EditorGUILayout.BeginHorizontal();
            if (names.Length > 0)
            {
                int index = Mathf.Max(0, settings.presets.FindIndex(x => x.id == settings.selectedPresetId));
                int next = EditorGUILayout.Popup("Editing", index, names);
                if (next != index) { settings.selectedPresetId = settings.presets[next].id; Save("Select preset"); }
            }
            if (GUILayout.Button("Create", GUILayout.Width(72)))
            {
                var p = new AvatarPreset { name = "Preset " + (settings.presets.Count + 1) };
                settings.presets.Add(p); settings.selectedPresetId = p.id; Save("Create preset");
            }
            EditorGUILayout.EndHorizontal();
            var preset = settings.FindPreset(settings.selectedPresetId);
            if (preset == null) { EditorGUILayout.HelpBox("No presets yet. Create one to start.", MessageType.Info); return; }
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            var oldName = preset.name;
            preset.name = EditorGUILayout.TextField("Name", preset.name);
            if (!string.Equals(oldName, preset.name, StringComparison.Ordinal)) Save("Rename preset");
            var duplicateNames = PresetValidator.ValidatePresetNames(settings);
            if (duplicateNames.Count > 0) EditorGUILayout.HelpBox(string.Join("\n", duplicateNames), MessageType.Error);
            EditorGUILayout.BeginHorizontal();
            if (GUILayout.Button("Duplicate"))
            {
                var copy = new AvatarPreset { name = preset.name + " Copy", selectedOptionIds = new List<string>(preset.selectedOptionIds), blueprintId = "", uploadStatus = "Not queued" };
                settings.presets.Add(copy); settings.selectedPresetId = copy.id; Save("Duplicate preset");
            }
            if (GUILayout.Button("Delete") && EditorUtility.DisplayDialog("Delete preset?", "Delete '" + preset.name + "'?", "Delete", "Cancel"))
            {
                settings.presets.Remove(preset);
                settings.selectedPresetId = settings.presets.Count == 0 ? "" : settings.presets[0].id;
                Save("Delete preset");
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.EndVertical();
                return;
            }
            EditorGUILayout.EndHorizontal();
            preset.blueprintId = EditorGUILayout.TextField("Blueprint ID (DEMO)", preset.blueprintId);
            preset.includeInUpload = EditorGUILayout.Toggle("Select for upload", preset.includeInUpload);
            EditorGUILayout.EndVertical();
            foreach (var group in settings.groups)
            {
                EditorGUILayout.LabelField(group.name + " / " + ModeLabel(group.mode), EditorStyles.boldLabel);
                if (group.mode == GroupMode.AlwaysIncluded)
                {
                    EditorGUILayout.HelpBox("Always included: " + (group.options.Count == 0 ? "No options configured." : string.Join(", ", group.options.ConvertAll(x => x.name).ToArray())), MessageType.None);
                    continue;
                }
                foreach (var option in group.options)
                {
                    bool selected = preset.selectedOptionIds.Contains(option.id);
                    bool next = group.mode == GroupMode.ChooseOne
                        ? EditorGUILayout.ToggleLeft(option.name, selected)
                        : EditorGUILayout.Toggle(option.name, selected);
                    if (next != selected)
                    {
                        if (next && group.mode == GroupMode.ChooseOne)
                            foreach (var other in group.options) preset.selectedOptionIds.Remove(other.id);
                        if (next) { if (!preset.selectedOptionIds.Contains(option.id)) preset.selectedOptionIds.Add(option.id); }
                        else preset.selectedOptionIds.Remove(option.id);
                        Save("Edit preset selection");
                    }
                }
            }
            var issues = PresetValidator.Validate(preset, settings);
            if (issues.Count > 0) EditorGUILayout.HelpBox("Needs attention:\n- " + string.Join("\n- ", issues), MessageType.Warning);
            else EditorGUILayout.HelpBox("Preset selection passes the configured constraints.", MessageType.Info);
        }

        private void DrawPreview()
        {
            SectionHeader("Selection preview / SIMULATION", "This view computes intended inclusion from saved targets and preset choices. It does not clone, activate, modify or build avatar objects.");
            var preset = settings.FindPreset(settings.selectedPresetId);
            if (settings.AvatarRoot == null) EditorGUILayout.HelpBox("Choose an avatar root in Configure to preview its target references.", MessageType.Warning);
            if (preset == null) { EditorGUILayout.HelpBox("Create or select a preset first.", MessageType.Info); return; }
            EditorGUILayout.LabelField("Preset", preset.name, EditorStyles.boldLabel);
            var issues = PresetValidator.Validate(preset, settings);
            if (issues.Count > 0) EditorGUILayout.HelpBox(string.Join("\n", issues), MessageType.Error);
            foreach (var group in settings.groups)
            {
                EditorGUILayout.LabelField(group.name, EditorStyles.boldLabel);
                foreach (var option in group.options)
                {
                    bool enabled = group.mode == GroupMode.AlwaysIncluded || preset.selectedOptionIds.Contains(option.id);
                    EditorGUILayout.LabelField((enabled ? "INCLUDED  " : "Excluded  ") + option.name, EditorStyles.miniLabel);
                    if (option.targetIds.Count == 0) EditorGUILayout.LabelField("    No inclusion targets assigned", EditorStyles.miniLabel);
                    foreach (var id in option.targetIds)
                    {
                        var target = AvatarPresetSettings.Resolve(id);
                        EditorGUILayout.LabelField("    " + (target == null ? "Missing target reference" : target.name) + (enabled ? " -> included (simulated)" : " -> excluded (simulated)"), EditorStyles.miniLabel);
                    }
                }
            }
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("Expressions Menu / REPRESENTATIVE DEMO", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("Demo only: Outfit (button), Style (toggle), Accessories (two toggles). No VRChat SDK or Expressions Menu discovery is connected.", MessageType.None);
        }

        private void DrawPublish()
        {
            SectionHeader("Publish queue / DEMO", "No validation SDK, build pipeline, authentication or network upload is connected. Queue entries and IDs are illustrative local data only.");
            settings.uploadPlatform = (UploadPlatform)EditorGUILayout.EnumPopup("Target platform", settings.uploadPlatform);
            if (GUILayout.Button("Queue selected presets (DEMO)")) QueueSelected();
            int selectedCount = settings.presets.FindAll(x => x.includeInUpload).Count;
            EditorGUILayout.LabelField(selectedCount + " preset(s) selected");
            foreach (var preset in settings.presets)
            {
                EditorGUILayout.BeginVertical(EditorStyles.helpBox);
                EditorGUILayout.LabelField(preset.name + (preset.includeInUpload ? " / selected" : ""), EditorStyles.boldLabel);
                EditorGUILayout.LabelField("Blueprint ID (DEMO)", string.IsNullOrWhiteSpace(preset.blueprintId) ? "(not assigned)" : preset.blueprintId);
                EditorGUILayout.LabelField("Status (DEMO)", preset.uploadStatus);
                EditorGUILayout.EndVertical();
            }
            EditorGUILayout.LabelField("Queue history (DEMO)", EditorStyles.boldLabel);
            if (settings.queue.Count == 0) EditorGUILayout.HelpBox("Queue is empty. Select presets in Presets and queue them here.", MessageType.Info);
            foreach (var item in settings.queue)
            {
                var queuedPreset = settings.FindPreset(item.presetId);
                EditorGUILayout.LabelField((queuedPreset == null ? "Deleted preset" : queuedPreset.name) + " / " + item.platform + " / " + item.status + " / " + item.blueprintId);
            }
        }

        private void QueueSelected()
        {
            var chosen = settings.presets.FindAll(x => x.includeInUpload);
            if (chosen.Count == 0) { EditorUtility.DisplayDialog("Nothing selected", "Select one or more presets in the Presets tab.", "OK"); return; }
            foreach (var preset in chosen)
            {
                var issues = PresetValidator.Validate(preset, settings);
                string status = issues.Count == 0 ? "Validated (DEMO) -> Build simulated (DEMO) -> Upload simulated (DEMO)" : "Blocked by validation (DEMO): " + string.Join("; ", issues);
                string id = string.IsNullOrWhiteSpace(preset.blueprintId) ? "DEMO-" + preset.id.Substring(0, 8).ToUpperInvariant() : preset.blueprintId + " (DEMO)";
                preset.uploadStatus = status;
                settings.queue.Add(new UploadQueueItem { presetId = preset.id, platform = settings.uploadPlatform, status = status, blueprintId = id });
            }
            Save("Queue demo uploads");
        }

        private void RemoveOption(string optionId)
        {
            foreach (var group in settings.groups) group.options.RemoveAll(x => x.id == optionId);
            foreach (var preset in settings.presets) preset.selectedOptionIds.RemoveAll(x => x == optionId);
            settings.rules.RemoveAll(x => x.firstOptionId == optionId || x.secondOptionId == optionId);
        }

        private void RemoveGroup(FeatureGroup group)
        {
            var removedIds = group.options.ConvertAll(x => x.id);
            settings.groups.Remove(group);
            foreach (var preset in settings.presets) preset.selectedOptionIds.RemoveAll(x => removedIds.Contains(x));
            settings.rules.RemoveAll(x => removedIds.Contains(x.firstOptionId) || removedIds.Contains(x.secondOptionId));
        }

        private string[] GetOptionLabels(out List<string> ids)
        {
            ids = new List<string>(); var labels = new List<string>();
            foreach (var group in settings.groups)
                foreach (var option in group.options) { ids.Add(option.id); labels.Add(group.name + " / " + option.name); }
            return labels.ToArray();
        }

        private static string ModeLabel(GroupMode mode)
        {
            if (mode == GroupMode.AlwaysIncluded) return "always included";
            return mode == GroupMode.ChooseOne ? "choose one" : "multiple allowed";
        }

        private static void SectionHeader(string title, string detail)
        {
            EditorGUILayout.Space(6); EditorGUILayout.LabelField(title, EditorStyles.boldLabel); EditorGUILayout.HelpBox(detail, MessageType.None);
        }
    }
}
