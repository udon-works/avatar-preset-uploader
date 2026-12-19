
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace UdonWorks.AvatarPresetUploader
{
    public sealed class AvatarPresetUploaderWindow : EditorWindow
    {
        const string SettingsPath = "Assets/AvatarPresetUploader/AvatarPresetUploaderSettings.asset";
        AvatarPresetSettings settings;
        int tab, decisionFilter = -1, uploadFilter = -1, pendingHistoryFilter = -1;
        Vector2 configureScroll, filterScroll, cardsScroll, errorScroll;
        float tableScrollY;
        bool showRawLog, followActiveRows = true;
        readonly Dictionary<string, FilterChoice> optionFilters = new Dictionary<string, FilterChoice>();
        readonly CombinationThumbnailCache thumbnails = new CombinationThumbnailCache();
        CombinationPreviewStage previewStage;
        Stage previousStage;
        bool previewOpen, saveRegistered;
        double lastTick;
        static readonly string[] TabLabels = { "1. Configure", "2. Combinations", "3. Build & Publish" };
        static readonly UploadPlatform[] Platforms = AvatarPresetSettings.AllPlatforms;

        [MenuItem("Tools/Udon Works/Avatar Preset Uploader")]
        public static void Open() { var w = GetWindow<AvatarPresetUploaderWindow>(); w.titleContent = new GUIContent("Avatar Presets"); w.minSize = new Vector2(620, 440); }
        void OnEnable() { settings = LoadOrCreate(); CombinationEngine.Reconcile(settings); Resume(); lastTick = EditorApplication.timeSinceStartup; EditorApplication.update += Tick; }
        void OnDisable() { EditorApplication.update -= Tick; ClosePreview(); thumbnails.Dispose(); SaveNow(); }

        static AvatarPresetSettings LoadOrCreate()
        {
            var s = AssetDatabase.LoadAssetAtPath<AvatarPresetSettings>(SettingsPath); if (s) return s;
            if (!AssetDatabase.IsValidFolder("Assets/AvatarPresetUploader")) AssetDatabase.CreateFolder("Assets", "AvatarPresetUploader");
            s = CreateInstance<AvatarPresetSettings>();
            s.groups.Add(new FeatureGroup { name = "Style", mode = GroupMode.ChooseOne, options = new List<PresetOption> { new PresetOption { name = "Casual" }, new PresetOption { name = "Formal" } } });
            s.groups.Add(new FeatureGroup { name = "Accessories", mode = GroupMode.MultipleAllowed, options = new List<PresetOption> { new PresetOption { name = "Hat" }, new PresetOption { name = "Glasses" } } });
            CombinationEngine.Reconcile(s); AssetDatabase.CreateAsset(s, SettingsPath); AssetDatabase.SaveAssets(); return s;
        }
        void Resume() { DemoPipeline.RecoverInterrupted(settings); }
        void Tick()
        {
            if (settings == null || !DemoPipeline.HasWork(settings)) return;
            var now = EditorApplication.timeSinceStartup; DemoPipeline.Tick(settings, Mathf.Clamp((float)(now - lastTick), 0, .25f)); lastTick = now;
            EditorUtility.SetDirty(settings); ScheduleSave(); Repaint();
        }
        void Save(string label) { Undo.SetCurrentGroupName(label); CombinationEngine.SyncObsoleteUploads(settings); EditorUtility.SetDirty(settings); ScheduleSave(); Repaint(); }
        void ScheduleSave() { if (saveRegistered) return; EditorApplication.delayCall += SaveDelayed; saveRegistered = true; }
        void SaveDelayed() { saveRegistered = false; if (settings) AssetDatabase.SaveAssets(); }
        void SaveNow() { if (saveRegistered) { EditorApplication.delayCall -= SaveDelayed; saveRegistered = false; } if (settings) AssetDatabase.SaveAssets(); }

        void OnGUI()
        {
            if (!settings) settings = LoadOrCreate();
            var oldTab = tab; GUILayout.Space(5); GUILayout.Label("Avatar Preset Uploader / INTERACTIVE PROTOTYPE", EditorStyles.largeLabel);
            EditorGUILayout.HelpBox("DEMO ONLY · Build, upload, preview, error and deletion flows are simulated. No SDK or network calls.", MessageType.Info);
            int pendingCount = settings.combinations.Count(x => x.wasPresent && x.decision == CombinationDecision.Pending);
            TabLabels[1] = "2. Combinations" + (pendingCount > 0 ? " (" + pendingCount + ")" : "");
            tab = GUILayout.Toolbar(tab, TabLabels, GUILayout.Height(26)); if (oldTab != tab && tab != 1) ClosePreview();
            float contentTop = GUILayoutUtility.GetLastRect().yMax + 4;
            EditorGUI.BeginChangeCheck();
            if (tab == 0) DrawConfigure(); else if (tab == 1) DrawCombinations(); else DrawPublish(contentTop);
            if (EditorGUI.EndChangeCheck()) { CombinationEngine.SyncObsoleteUploads(settings); EditorUtility.SetDirty(settings); ScheduleSave(); }
        }

        void DrawConfigure()
        {
            configureScroll = EditorGUILayout.BeginScrollView(configureScroll);
            EditorGUILayout.LabelField("Source and registered features", EditorStyles.boldLabel);
            EditorGUILayout.HelpBox("One source avatar or prefab. Registered options contribute target objects; unregistered objects remain untouched.", MessageType.None);
            var src = (GameObject)EditorGUILayout.ObjectField("Source avatar / prefab", settings.AvatarRoot, typeof(GameObject), true);
            if (src != settings.AvatarRoot) { settings.avatarRootId = AvatarPresetSettings.GetObjectId(src); Save("Set source"); }
            for (int gi = 0; gi < settings.groups.Count; gi++)
            {
                var g = settings.groups[gi]; EditorGUILayout.BeginVertical(EditorStyles.helpBox); EditorGUILayout.BeginHorizontal();
                g.name = EditorGUILayout.TextField("Group", g.name); g.mode = (GroupMode)EditorGUILayout.EnumPopup(g.mode, GUILayout.Width(150));
                if (GUILayout.Button("↑", GUILayout.Width(26)) && gi > 0) { settings.groups.RemoveAt(gi); settings.groups.Insert(gi - 1, g); Save("Move group up"); EditorGUILayout.EndHorizontal(); EditorGUILayout.EndVertical(); break; }
                if (GUILayout.Button("↓", GUILayout.Width(26)) && gi < settings.groups.Count - 1) { settings.groups.RemoveAt(gi); settings.groups.Insert(gi + 1, g); Save("Move group down"); EditorGUILayout.EndHorizontal(); EditorGUILayout.EndVertical(); break; }
                if (GUILayout.Button("Remove", GUILayout.Width(62))) { settings.groups.RemoveAt(gi); CombinationEngine.Reconcile(settings); Save("Remove group"); EditorGUILayout.EndHorizontal(); EditorGUILayout.EndVertical(); break; }
                EditorGUILayout.EndHorizontal();
                for (int oi = 0; oi < g.options.Count; oi++)
                {
                    var o = g.options[oi]; EditorGUILayout.BeginVertical(EditorStyles.helpBox); EditorGUILayout.BeginHorizontal();
                    o.name = EditorGUILayout.TextField("Option", o.name);
                    if (GUILayout.Button("Remove", GUILayout.Width(62))) { g.options.RemoveAt(oi); CombinationEngine.Reconcile(settings); Save("Remove option"); EditorGUILayout.EndHorizontal(); EditorGUILayout.EndVertical(); break; }
                    EditorGUILayout.EndHorizontal();
                    for (int ti = 0; ti < o.targetIds.Count; ti++) { var before = AvatarPresetSettings.Resolve(o.targetIds[ti]); var after = (GameObject)EditorGUILayout.ObjectField("Target", before, typeof(GameObject), true); if (after != before) { o.targetIds[ti] = AvatarPresetSettings.GetObjectId(after); Save("Set option target"); } }
                    if (GUILayout.Button("Add target")) { o.targetIds.Add(""); Save("Add target"); } EditorGUILayout.EndVertical();
                }
                if (GUILayout.Button("Add option")) { g.options.Add(new PresetOption()); Save("Add option"); } EditorGUILayout.EndVertical();
            }
            if (GUILayout.Button("Add feature group")) { settings.groups.Add(new FeatureGroup()); Save("Add group"); }
            EditorGUILayout.Space(8); EditorGUILayout.LabelField("Mutual exclusions", EditorStyles.boldLabel);
            var labels = new List<string> { "(Choose option)" }; var ids = new List<string> { "" };
            foreach (var g in settings.groups) foreach (var o in g.options) { labels.Add(g.name + " / " + o.name); ids.Add(o.id); }
            for (int i = 0; i < settings.rules.Count; i++)
            {
                var r = settings.rules[i]; EditorGUILayout.BeginHorizontal(EditorStyles.helpBox); r.name = EditorGUILayout.TextField(r.name);
                int a = Mathf.Max(0, ids.IndexOf(r.firstOptionId)), b = Mathf.Max(0, ids.IndexOf(r.secondOptionId)); a = EditorGUILayout.Popup(a, labels.ToArray()); b = EditorGUILayout.Popup(b, labels.ToArray());
                if (a > 0) r.firstOptionId = ids[a]; if (b > 0) r.secondOptionId = ids[b];
                if (GUILayout.Button("×", GUILayout.Width(25))) { settings.rules.RemoveAt(i); CombinationEngine.Reconcile(settings); Save("Remove exclusion"); EditorGUILayout.EndHorizontal(); break; }
                EditorGUILayout.EndHorizontal();
            }
            using (new EditorGUI.DisabledScope(ids.Count < 3)) if (GUILayout.Button("Add mutual exclusion")) { settings.rules.Add(new ExclusionRule { name = "New exclusion", firstOptionId = ids[1], secondOptionId = ids[2] }); CombinationEngine.Reconcile(settings); Save("Add exclusion"); }
            if (GUILayout.Button("Apply group changes and regenerate")) { CombinationEngine.Reconcile(settings); Save("Regenerate combinations"); }
            EditorGUILayout.EndScrollView();
        }
        void DrawCombinations()
        {
            int pending = settings.combinations.Count(x => x.wasPresent && x.decision == CombinationDecision.Pending);
            if (pending > 0) EditorGUILayout.HelpBox(pending + " decision(s) pending. Recommendations are not confirmed.", MessageType.Warning);
            EditorGUILayout.BeginHorizontal(); DrawFilters(); DrawCards(); EditorGUILayout.EndHorizontal();
            var selected = settings.FindCombination(settings.selectedCombinationId);
            if (selected != null && selected.wasPresent) DrawDetail(selected);
        }
        void DrawFilters()
        {
            EditorGUILayout.BeginVertical(GUILayout.Width(Mathf.Clamp(position.width * .29f, 180, 260)));
            EditorGUILayout.LabelField("Filters · AND", EditorStyles.boldLabel); filterScroll = EditorGUILayout.BeginScrollView(filterScroll, GUILayout.Height(Mathf.Max(220, position.height - 235)));
            settings.search = EditorGUILayout.TextField("Name", settings.search);
            if (GUILayout.Button("Reset filters")) { optionFilters.Clear(); decisionFilter = uploadFilter = pendingHistoryFilter = -1; settings.search = ""; }
            foreach (var g in settings.groups)
            {
                bool open = settings.expandedFilters.Contains(g.id); bool next = EditorGUILayout.Foldout(open, g.name, true);
                if (next != open) { if (next) settings.expandedFilters.Add(g.id); else settings.expandedFilters.Remove(g.id); }
                if (next) foreach (var o in g.options) { FilterChoice f; if (!optionFilters.TryGetValue(o.id, out f)) f = FilterChoice.Any; var nf = (FilterChoice)EditorGUILayout.EnumPopup(o.name, f); if (nf != f) optionFilters[o.id] = nf; }
            }
            EditorGUILayout.LabelField("Decision", EditorStyles.boldLabel);
            if (GUILayout.Button("Any decision")) decisionFilter = -1; if (GUILayout.Button("Pending only")) decisionFilter = 0; if (GUILayout.Button("Enabled")) decisionFilter = 1; if (GUILayout.Button("Disabled")) decisionFilter = 2;
            EditorGUILayout.LabelField("Pending history", EditorStyles.boldLabel);
            if (GUILayout.Button("Any pending")) pendingHistoryFilter = -1; if (GUILayout.Button("New pending")) pendingHistoryFilter = 0; if (GUILayout.Button("Reappeared pending")) pendingHistoryFilter = 1;
            EditorGUILayout.LabelField("Upload status", EditorStyles.boldLabel);
            if (GUILayout.Button("Any upload")) uploadFilter = -1; if (GUILayout.Button("Unpublished / unknown")) uploadFilter = 0; if (GUILayout.Button("Uploaded")) uploadFilter = 1; if (GUILayout.Button("Failed")) uploadFilter = 2;
            EditorGUILayout.EndScrollView(); EditorGUILayout.EndVertical();
        }
        List<CombinationRecord> Visible()
        {
            return settings.combinations.Where(c => c.wasPresent && Match(c)).ToList();
        }
        bool Match(CombinationRecord c)
        {
            var name = settings.DisplayName(c); if (!string.IsNullOrWhiteSpace(settings.search) && name.IndexOf(settings.search, StringComparison.OrdinalIgnoreCase) < 0) return false;
            foreach (var f in optionFilters) { bool has = c.optionIds.Contains(f.Key); if (f.Value == FilterChoice.Include && !has || f.Value == FilterChoice.Exclude && has) return false; }
            if (decisionFilter == 0 && c.decision != CombinationDecision.Pending || decisionFilter == 1 && c.decision != CombinationDecision.Enabled || decisionFilter == 2 && c.decision != CombinationDecision.Disabled) return false;
            if (pendingHistoryFilter == 0 && (c.decision != CombinationDecision.Pending || c.confirmedBefore) || pendingHistoryFilter == 1 && (c.decision != CombinationDecision.Pending || !c.confirmedBefore)) return false;
            if (uploadFilter >= 0)
            {
                bool uploaded = settings.platforms.Any(p => p.combinationId == c.id && p.upload == OperationStatus.Uploaded);
                bool failed = settings.platforms.Any(p => p.combinationId == c.id && (p.build == OperationStatus.BuildFailed || p.upload == OperationStatus.UploadFailed));
                if (uploadFilter == 0 && uploaded || uploadFilter == 1 && !uploaded || uploadFilter == 2 && !failed) return false;
            }
            return true;
        }
        void DrawCards()
        {
            var cards = Visible(); EditorGUILayout.BeginVertical(); EditorGUILayout.BeginHorizontal(); GUILayout.Label(cards.Count + " combination(s)", EditorStyles.boldLabel);
            if (GUILayout.Button("Confirm recommendations", GUILayout.Width(Mathf.Min(175, position.width * .25f)))) ApplyPending(0, false);
            if (GUILayout.Button("More pending ▾", GUILayout.Width(Mathf.Min(140, position.width * .21f)))) PendingMenu();
            if (GUILayout.Button("Bulk enabled ▾", GUILayout.Width(Mathf.Min(140, position.width * .21f)))) EnabledMenu(); EditorGUILayout.EndHorizontal();
            float viewportHeight = Mathf.Max(220, position.height - 235);
            cardsScroll = EditorGUILayout.BeginScrollView(cardsScroll, GUILayout.Height(viewportHeight));
            int columns = Mathf.Max(1, Mathf.FloorToInt((position.width - 280) / 174));
            int rowCount = (cards.Count + columns - 1) / columns;
            int firstRow = Mathf.Clamp(Mathf.FloorToInt(cardsScroll.y / 150), 0, rowCount);
            int lastRow = Mathf.Clamp(Mathf.CeilToInt((cardsScroll.y + viewportHeight) / 150), firstRow, rowCount);
            GUILayout.Space(firstRow * 150);
            for (int i = firstRow * columns; i < Math.Min(cards.Count, lastRow * columns); i += columns)
            {
                EditorGUILayout.BeginHorizontal(); for (int j = 0; j < columns && i + j < cards.Count; j++) DrawCard(cards[i + j]); EditorGUILayout.EndHorizontal();
            }
            if (cards.Count == 0) EditorGUILayout.HelpBox("No combinations match these filters.", MessageType.Info);
            else GUILayout.Space(Mathf.Max(0, (rowCount - lastRow) * 150));
            EditorGUILayout.EndScrollView(); EditorGUILayout.EndVertical();
        }
        void DrawCard(CombinationRecord c)
        {
            GUIStyle cardStyle = c.id == settings.selectedCombinationId ? GUI.skin.FindStyle("selectionRect") ?? EditorStyles.helpBox : EditorStyles.helpBox;
            EditorGUILayout.BeginVertical(cardStyle, GUILayout.Width(160), GUILayout.Height(142));
            bool imageSelected = GUILayout.Button(thumbnails.Get(c.id), GUIStyle.none, GUILayout.Width(148), GUILayout.Height(68));
            bool nameSelected = GUILayout.Button(settings.DisplayName(c), EditorStyles.boldLabel, GUILayout.Height(24));
            if (imageSelected || nameSelected) { settings.selectedCombinationId = c.id; Save("Select card preview"); }
            GUILayout.Label(Decision(c), EditorStyles.miniLabel); EditorGUILayout.BeginHorizontal();
            using (new EditorGUI.DisabledScope(c.decision != CombinationDecision.Pending))
            { if (GUILayout.Button("Enable")) Confirm(c, true); if (GUILayout.Button("Disable")) Confirm(c, false); }
            EditorGUILayout.EndHorizontal(); EditorGUILayout.EndVertical();
        }
        void DrawDetail(CombinationRecord c)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox); EditorGUILayout.BeginHorizontal(); EditorGUILayout.LabelField("Selected card", EditorStyles.boldLabel);
            c.nameOverride = EditorGUILayout.TextField("Name override", c.nameOverride, GUILayout.MaxWidth(420)); EditorGUILayout.EndHorizontal();
            EditorGUILayout.LabelField("Canonical ID: " + c.id, EditorStyles.miniLabel); EditorGUILayout.LabelField("Decision: " + Decision(c));
            if (GUILayout.Button(previewOpen ? "Close isolated Scene preview" : "Open isolated Scene preview · DEMO")) TogglePreview(c);
            if (previewOpen) EditorGUILayout.HelpBox("Scene view shows a disposable preview stage. Orbit, pan and zoom there; closing restores the previous stage.", MessageType.Info);
            EditorGUILayout.EndVertical();
        }
        static string Decision(CombinationRecord c) { return c.decision == CombinationDecision.Pending ? "PENDING · recommends " + (c.recommendedEnabled ? "Enabled" : "Disabled") : c.decision.ToString(); }
        void Confirm(CombinationRecord c, bool value) { c.decision = value ? CombinationDecision.Enabled : CombinationDecision.Disabled; c.lastConfirmedEnabled = value; Save("Confirm combination"); }
        void PendingMenu()
        {
            var m = new GenericMenu();
            m.AddItem(new GUIContent("Filtered pending / Opposite recommendations"), false, () => ApplyPending(1, false));
            m.AddItem(new GUIContent("Filtered pending / Enable all"), false, () => ApplyPending(2, false)); m.AddItem(new GUIContent("Filtered pending / Disable all"), false, () => ApplyPending(3, false));
            m.AddSeparator(""); m.AddItem(new GUIContent("All pending / Apply recommendations"), false, () => ApplyPending(0, true)); m.AddItem(new GUIContent("All pending / Opposite recommendations"), false, () => ApplyPending(1, true));
            m.AddItem(new GUIContent("All pending / Enable all"), false, () => ApplyPending(2, true)); m.AddItem(new GUIContent("All pending / Disable all"), false, () => ApplyPending(3, true)); m.ShowAsContext();
        }
        void ApplyPending(int mode, bool all)
        {
            var rows = all ? settings.combinations.Where(x => x.wasPresent) : Visible();
            DemoPipeline.ConfirmPending(rows, mode == 0 ? PendingAction.Recommendations : mode == 1 ? PendingAction.OppositeRecommendations : mode == 2 ? PendingAction.EnableAll : PendingAction.DisableAll);
            Save("Bulk confirm pending");
        }
        void EnabledMenu()
        {
            var m = new GenericMenu(); m.AddItem(new GUIContent("Filtered / Enable"), false, () => SetEnabled(true, true)); m.AddItem(new GUIContent("Filtered / Disable"), false, () => SetEnabled(false, true));
            m.AddItem(new GUIContent("All / Enable"), false, () => SetEnabled(true, false)); m.AddItem(new GUIContent("All / Disable"), false, () => SetEnabled(false, false)); m.ShowAsContext();
        }
        void SetEnabled(bool value, bool filtered) { var rows = filtered ? Visible() : settings.combinations.Where(x => x.wasPresent).ToList(); foreach (var c in rows) { c.decision = value ? CombinationDecision.Enabled : CombinationDecision.Disabled; c.lastConfirmedEnabled = c.recommendedEnabled = value; } Save("Bulk enabled state"); }
        void DrawPublish(float top)
        {
            const float head = 58, foot = 54;
            var eligible = settings.combinations.Where(c => c.wasPresent && c.decision == CombinationDecision.Enabled).ToList();
            int pending = settings.combinations.Count(c => c.wasPresent && c.decision == CombinationDecision.Pending);
            int selected = settings.platforms.Count(p => p.selected && IsEligible(p.combinationId));
            var runOperations = settings.platforms.Where(p => !string.IsNullOrEmpty(p.attemptId) && IsEligible(p.combinationId)).ToList();
            int completed = runOperations.Count(p => p.upload == OperationStatus.Uploaded || p.build == OperationStatus.BuildFailed || p.upload == OperationStatus.UploadFailed || p.upload == OperationStatus.Canceled);
            GUI.BeginGroup(new Rect(0, top, position.width, head), EditorStyles.toolbar);
            GUILayout.Label("Build & Publish · SIMULATED", EditorStyles.boldLabel); GUILayout.Label("Eligible avatars " + eligible.Count + "   Selected operations " + selected + "   Run progress " + completed + "/" + runOperations.Count + "   Pending excluded " + pending, EditorStyles.miniLabel); GUI.EndGroup();
            float tableHeight = Mathf.Max(0, position.height - top - head - foot);
            GUILayout.BeginArea(new Rect(0, top + head, position.width, tableHeight)); DrawTable(eligible, tableHeight); GUILayout.EndArea();
            GUI.BeginGroup(new Rect(0, position.height - foot, position.width, foot), EditorStyles.toolbar); GUILayout.BeginHorizontal();
            if (GUILayout.Button("Select all ▾", EditorStyles.toolbarButton, GUILayout.Width(105))) SelectionMenu();
            if (GUILayout.Button("Reset recommendations", EditorStyles.toolbarButton, GUILayout.Width(150))) ResetSelections();
            if (GUILayout.Button("Demo failure ▾", EditorStyles.toolbarButton, GUILayout.Width(110))) FailureMenu();
            if (GUILayout.Button("Obsolete uploads", EditorStyles.toolbarButton, GUILayout.Width(125))) { settings.showObsolete = !settings.showObsolete; Save("Toggle obsolete uploads"); }
            if (GUILayout.Button(followActiveRows ? "Following active rows" : "Follow active rows", EditorStyles.toolbarButton, GUILayout.Width(145))) followActiveRows = true;
            GUILayout.FlexibleSpace();
            if (DemoPipeline.HasWork(settings)) { if (GUILayout.Button("Cancel simulation", GUILayout.Width(140))) { DemoPipeline.Cancel(settings); Save("Cancel simulation"); } }
            else using (new EditorGUI.DisabledScope(selected == 0))
                if (GUILayout.Button("Run / retry unfinished · DEMO", GUILayout.Width(205))) StartSimulation();
            GUILayout.EndHorizontal(); GUI.EndGroup();
            if (settings.showObsolete) DrawObsolete();
        }
        void DrawTable(List<CombinationRecord> eligible, float height)
        {
            float width = position.width; bool errors = !string.IsNullOrEmpty(settings.errorCombinationId);
            float listWidth = errors ? width * .62f : width; float totalHeight = 34 + eligible.Count * 42;
            if (Event.current.type == EventType.ScrollWheel && Event.current.mousePosition.x < listWidth && Event.current.mousePosition.y < height) followActiveRows = false;
            if (followActiveRows)
            {
                int active = eligible.FindIndex(c => settings.platforms.Any(p => p.combinationId == c.id && (p.build == OperationStatus.Queued || p.build == OperationStatus.Building || p.upload == OperationStatus.Queued || p.upload == OperationStatus.Uploading || p.upload == OperationStatus.Verifying)));
                if (active >= 0)
                {
                    float rowTop = 34 + active * 42;
                    if (rowTop < tableScrollY || rowTop + 42 > tableScrollY + height) tableScrollY = Mathf.Clamp(rowTop - Mathf.Max(0, height - 42), 0, Mathf.Max(0, totalHeight - height));
                }
            }
            var scroll = GUI.BeginScrollView(new Rect(0, 0, listWidth, height), new Vector2(0, tableScrollY), new Rect(0, 0, listWidth - 16, totalHeight)); tableScrollY = scroll.y;
            float contentWidth = listWidth - 16; GUI.Box(new Rect(0, 0, contentWidth, 34), GUIContent.none, EditorStyles.toolbar);
            GUI.Label(new Rect(8, 0, contentWidth * .29f, 22), "Avatar / execution", EditorStyles.boldLabel);
            var eligibleStates = settings.platforms.Where(s => IsEligible(s.combinationId)).ToList();
            bool allSelected = eligibleStates.Count > 0 && eligibleStates.All(s => s.selected);
            bool anySelected = eligibleStates.Any(s => s.selected);
            EditorGUI.showMixedValue = anySelected && !allSelected;
            bool nextAll = GUI.Toggle(new Rect(contentWidth * .30f, 5, 54, 20), allSelected, "All");
            EditorGUI.showMixedValue = false;
            if (nextAll != allSelected) SetAll(nextAll, true);
            float columnStart = contentWidth * .45f;
            float columnStep = contentWidth * .1833333f;
            for (int p = 0; p < Platforms.Length; p++)
            {
                float x = columnStart + p * columnStep; GUI.Label(new Rect(x, 0, columnStep, 18), PlatformName(Platforms[p]), EditorStyles.boldLabel);
                var col = settings.platforms.Where(s => s.platform == Platforms[p] && IsEligible(s.combinationId)).ToList();
                bool all = col.Count > 0 && col.All(s => s.selected); bool any = col.Any(s => s.selected);
                EditorGUI.showMixedValue = any && !all;
                bool next = GUI.Toggle(new Rect(x, 17, columnStep, 16), all, "Column");
                EditorGUI.showMixedValue = false;
                if (next != all) SetColumn(Platforms[p], next);
            }
            int first = Mathf.Max(0, Mathf.FloorToInt(tableScrollY / 42)); int last = Mathf.Min(eligible.Count, Mathf.CeilToInt((tableScrollY + height) / 42));
            for (int i = first; i < last; i++) DrawRow(eligible[i], i, contentWidth);
            GUI.EndScrollView(); if (errors) DrawError(new Rect(listWidth, 0, width - listWidth, height));
        }
        void DrawRow(CombinationRecord c, int i, float width)
        {
            float y = 34 + i * 42; if (i % 2 == 0) EditorGUI.DrawRect(new Rect(0, y, width, 42), new Color(.2f, .2f, .2f, .25f));
            GUI.Label(new Rect(8, y + 2, width * .29f, 18), settings.DisplayName(c)); GUI.Label(new Rect(8, y + 21, width * .29f, 17), "ID " + c.id.Substring(0, Math.Min(c.id.Length, 12)) + " · BP " + c.blueprintId, EditorStyles.miniLabel);
            bool row = Platforms.All(p => settings.FindPlatform(c.id, p).selected); bool anyRow = Platforms.Any(p => settings.FindPlatform(c.id, p).selected);
            EditorGUI.showMixedValue = anyRow && !row;
            bool nrow = GUI.Toggle(new Rect(width * .30f, y + 8, 54, 22), row, "Row");
            EditorGUI.showMixedValue = false;
            if (row != nrow) SetRow(c, nrow);
            for (int p = 0; p < Platforms.Length; p++)
            {
                float step = width * .1833333f, x = width * .45f + p * step; var state = settings.FindPlatform(c.id, Platforms[p]); bool latest = state.upload == OperationStatus.Uploaded;
                bool next = GUI.Toggle(new Rect(x, y + 1, step, 19), state.selected, "Select"); if (next != state.selected) SelectOne(state, next, latest);
                string status = state.upload == OperationStatus.Uploaded ? "Uploaded DEMO" : state.upload == OperationStatus.Verifying ? "Verifying DEMO" : state.upload == OperationStatus.UploadFailed ? "Upload failed DEMO" : state.build == OperationStatus.BuildFailed ? "Build failed DEMO" : state.upload == OperationStatus.Uploading ? "Uploading DEMO" : state.build == OperationStatus.Building ? "Building DEMO" : state.build == OperationStatus.Canceled || state.upload == OperationStatus.Canceled ? "Canceled DEMO" : state.build == OperationStatus.Queued || state.upload == OperationStatus.Queued ? "Queued DEMO" : state.build == OperationStatus.Built ? "Built DEMO" : "Not uploaded · DEMO";
                if (GUI.Button(new Rect(x, y + 21, Mathf.Max(56, step - 3), 17), status, EditorStyles.miniButton) && (state.build == OperationStatus.BuildFailed || state.upload == OperationStatus.UploadFailed)) { settings.errorCombinationId = c.id; settings.errorPlatform = Platforms[p]; }
                if (state.build == OperationStatus.Building || state.upload == OperationStatus.Uploading) EditorGUI.ProgressBar(new Rect(x + step - 21, y + 4, 19, 12), state.progress, "");
            }
        }
        void SelectOne(PlatformRecord s, bool value, bool latest)
        {
            if (!value) { s.selected = false; Save("Deselect platform"); return; }
            if (latest) { int choice = EditorUtility.DisplayDialogComplex("Latest target warning · DEMO", "Already marked uploaded. This prototype cannot verify the remote version.", "Select all", "Cancel", "Select non-latest only"); if (choice != 0) return; }
            s.selected = true; Save("Select platform");
        }
        void SetRow(CombinationRecord c, bool value)
        {
            var latest = Platforms.Where(p => settings.FindPlatform(c.id, p).upload == OperationStatus.Uploaded).ToList(); int choice = 0;
            if (value && latest.Count > 0) { choice = EditorUtility.DisplayDialogComplex("Latest targets warning · DEMO", "Row includes uploaded platforms. Choose once for this bulk action.", "Select all", "Cancel", "Non-latest only"); if (choice == 1) return; }
            foreach (var p in Platforms) { var s = settings.FindPlatform(c.id, p); s.selected = value && (choice == 0 || s.upload != OperationStatus.Uploaded); } Save("Select row");
        }
        void SetColumn(UploadPlatform platform, bool value)
        {
            var rows = settings.platforms.Where(s => s.platform == platform && IsEligible(s.combinationId)).ToList();
            int choice = 0; if (value && rows.Any(s => s.upload == OperationStatus.Uploaded)) { choice = EditorUtility.DisplayDialogComplex("Latest targets warning · DEMO", "Column includes uploaded platforms. Choose once.", "Select all", "Cancel", "Non-latest only"); if (choice == 1) return; }
            foreach (var s in rows) s.selected = value && (choice == 0 || s.upload != OperationStatus.Uploaded); Save("Select column");
        }
        void SelectionMenu()
        {
            var m = new GenericMenu(); m.AddItem(new GUIContent("Whole table / Select all"), false, () => SetAll(true, true)); m.AddItem(new GUIContent("Whole table / Non-latest only"), false, () => SetAll(true, false)); m.AddItem(new GUIContent("Whole table / Clear"), false, () => SetAll(false, false)); m.ShowAsContext();
        }
        void SetAll(bool value, bool warn)
        {
            var rows = settings.platforms.Where(s => IsEligible(s.combinationId)).ToList(); int choice = 0;
            if (value && warn && rows.Any(s => s.upload == OperationStatus.Uploaded)) { choice = EditorUtility.DisplayDialogComplex("Latest targets warning · DEMO", "Table selection includes uploaded targets.", "Select all", "Cancel", "Non-latest only"); if (choice == 1) return; }
            foreach (var s in rows) s.selected = value && (choice == 0 || s.upload != OperationStatus.Uploaded); Save("Select table targets");
        }
        void ResetSelections() { foreach (var s in settings.platforms) s.selected = s.upload != OperationStatus.Uploaded || s.build == OperationStatus.BuildFailed || s.upload == OperationStatus.UploadFailed; Save("Reset recommendations"); }
        void FailureMenu()
        {
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("Inject next build failure"), false, () => { settings.failNextBuild = true; settings.failNextUpload = false; Save("Arm demo build failure"); });
            menu.AddItem(new GUIContent("Inject next upload failure"), false, () => { settings.failNextUpload = true; settings.failNextBuild = false; Save("Arm demo upload failure"); });
            menu.AddItem(new GUIContent("Clear failure injection"), false, () => { settings.failNextBuild = settings.failNextUpload = false; Save("Clear demo failure injection"); });
            menu.ShowAsContext();
        }
        void StartSimulation()
        {
            var ids = settings.platforms.Where(s => s.selected && IsEligible(s.combinationId)).Select(s => s.combinationId).Distinct().ToList();
            foreach (var id in ids)
            {
                var c = settings.FindCombination(id); if (c == null) continue;
                DemoPipeline.Queue(settings, c);
            }
            var unfinished = settings.platforms.Where(s => s.selected && IsEligible(s.combinationId) && s.upload != OperationStatus.Uploaded).ToList();
            if (settings.failNextBuild)
            {
                var target = unfinished.FirstOrDefault(s => s.build == OperationStatus.Queued);
                if (target != null) target.injectBuildFailure = true;
                settings.failNextBuild = false;
            }
            else if (settings.failNextUpload)
            {
                var target = unfinished.FirstOrDefault(s => s.build == OperationStatus.Built && s.upload == OperationStatus.Queued) ?? unfinished.FirstOrDefault(s => s.build == OperationStatus.Queued);
                if (target != null) target.injectUploadFailure = true;
                settings.failNextUpload = false;
            }
            Save("Run simulated pipeline");
        }
        void DrawError(Rect rect)
        {
            GUI.BeginGroup(rect, EditorStyles.helpBox); GUILayout.Label("Error details · DEMO", EditorStyles.boldLabel); var s = settings.FindPlatform(settings.errorCombinationId, settings.errorPlatform);
            if (s != null)
            {
                GUILayout.Label(settings.DisplayName(settings.FindCombination(s.combinationId)) + " / " + PlatformName(s.platform)); GUILayout.Label("Failed stage: " + (s.build == OperationStatus.BuildFailed ? "Build" : "Upload"));
                errorScroll = GUILayout.BeginScrollView(errorScroll, GUILayout.Height(75)); GUILayout.Label(s.error, EditorStyles.wordWrappedLabel); GUILayout.EndScrollView();
                if (GUILayout.Button("Select related source object")) { var c = settings.FindCombination(s.combinationId); var target = c.optionIds.Select(settings.FindOption).Where(o => o != null).SelectMany(o => o.targetIds).Select(AvatarPresetSettings.Resolve).FirstOrDefault(o => o != null); if (target) Selection.activeGameObject = target; }
                showRawLog = EditorGUILayout.Foldout(showRawLog, "Raw log", true);
                if (showRawLog) { errorScroll = GUILayout.BeginScrollView(errorScroll, GUILayout.Height(70)); GUILayout.TextArea(s.rawLog); GUILayout.EndScrollView(); }
                if (GUILayout.Button("Copy raw log")) EditorGUIUtility.systemCopyBuffer = s.rawLog; if (GUILayout.Button("Show raw log")) EditorUtility.DisplayDialog("Raw demo log", s.rawLog, "Close");
                GUILayout.Label("Retry keeps confirmed successful upload stages and requeues only unfinished work.", EditorStyles.wordWrappedMiniLabel);
                if (GUILayout.Button("Retry failed / unfinished")) StartSimulation();
            }
            if (GUILayout.Button("Previous error")) NavigateError(-1); if (GUILayout.Button("Next error")) NavigateError(1); if (GUILayout.Button("Close")) settings.errorCombinationId = ""; GUI.EndGroup();
        }
        void NavigateError(int dir)
        {
            var failed = settings.platforms.Where(s => s.build == OperationStatus.BuildFailed || s.upload == OperationStatus.UploadFailed).ToList(); if (failed.Count == 0) return;
            int at = failed.FindIndex(s => s.combinationId == settings.errorCombinationId && s.platform == settings.errorPlatform); var n = failed[(at + dir + failed.Count) % failed.Count]; settings.errorCombinationId = n.combinationId; settings.errorPlatform = n.platform;
        }
        bool IsEligible(string id) { var combination = settings.FindCombination(id); return combination != null && combination.wasPresent && combination.decision == CombinationDecision.Enabled; }
        void DrawObsolete()
        {
            var rect = new Rect(position.width * .14f, position.height * .2f, position.width * .72f, position.height * .58f);
            GUI.Window(83452, rect, id =>
            {
                GUILayout.Label("Tool-managed obsolete uploads · DEMO", EditorStyles.boldLabel);
                foreach (var item in settings.obsoleteUploads.ToList())
                {
                    EditorGUILayout.BeginHorizontal(EditorStyles.helpBox); EditorGUILayout.LabelField(item.name + " / " + item.platform + " / " + item.blueprintId + " / " + item.state);
                    if (GUILayout.Button("Delete mock upload…", GUILayout.Width(140)) && EditorUtility.DisplayDialog("Delete mock upload?", "Remove this local demo record? No remote deletion occurs.", "Delete demo record", "Cancel")) { settings.obsoleteUploads.Remove(item); Save("Delete obsolete demo upload"); }
                    EditorGUILayout.EndHorizontal();
                }
                if (settings.obsoleteUploads.Count == 0) EditorGUILayout.HelpBox("No obsolete demo uploads.", MessageType.Info); if (GUILayout.Button("Close")) { settings.showObsolete = false; Save("Close obsolete uploads"); }
            }, "Obsolete upload management");
        }
        void TogglePreview(CombinationRecord c)
        {
            if (previewOpen) { ClosePreview(); return; }
            if (!settings.AvatarRoot) { EditorUtility.DisplayDialog("Source required", "Assign a scene object to open the isolated Scene preview.", "OK"); return; }
            previousStage = StageUtility.GetCurrentStage();
            previewStage = CreateInstance<CombinationPreviewStage>();
            previewStage.hideFlags = HideFlags.HideAndDontSave;
            previewStage.Initialize(settings.AvatarRoot, settings, c.optionIds, settings.DisplayName(c));
            StageUtility.GoToStage(previewStage, false);
            previewOpen = true;
        }
        void ClosePreview()
        {
            if (!previewOpen) return;
            var closingStage = previewStage;
            if (previousStage != null) StageUtility.GoToStage(previousStage, true); else StageUtility.GoToMainStage();
            previewOpen = false; previewStage = null; previousStage = null;
            if (closingStage != null) DestroyImmediate(closingStage);
        }
        internal static string RelativePath(Transform root, Transform target)
        {
            if (root == target) return ""; var parts = new Stack<string>(); var t = target;
            while (t != null && t != root) { parts.Push(t.name); t = t.parent; } return t == root ? string.Join("/", parts.ToArray()) : "";
        }
        static string PlatformName(UploadPlatform platform) { return platform == UploadPlatform.IOS ? "iOS" : platform.ToString(); }
    }
}
