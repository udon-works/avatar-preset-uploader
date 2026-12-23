
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditorInternal;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace UdonWorks.AvatarPresetUploader
{
    public sealed class AvatarPresetUploaderWindow : EditorWindow
    {
        const string SettingsPath = "Assets/AvatarPresetUploader/AvatarPresetUploaderSettings.asset";
        AvatarPresetSettings settings;
        int tab;
        Vector2 configureScroll, filterScroll, combinationsScroll, errorScroll, errorDetailScroll;
        float tableScrollY;
        bool showRawLog, followActiveRows = true;
        readonly Dictionary<string, bool> showAllGroups = new Dictionary<string, bool>();
        readonly Dictionary<string, string> groupSearch = new Dictionary<string, string>();
        readonly HashSet<string> collapsedConfigureGroups = new HashSet<string>();
        readonly HashSet<string> collapsedConfigureOptions = new HashSet<string>();
        readonly HashSet<string> visibleCombinationNameControls = new HashSet<string>();
        readonly Dictionary<string, string> combinationNameControlIds = new Dictionary<string, string>();
        string lastFocusedCombinationName;
        CombinationRecord requestedInfoPopup;
        Rect infoPopupAnchor;
        // ReorderableList mutates its IList before its reorder callback; these views keep that mutation outside the Undo-managed model.
        ReorderableList configureGroupList;
        List<FeatureGroup> configureGroupView;
        readonly Dictionary<string, ReorderableList> configureOptionLists = new Dictionary<string, ReorderableList>();
        readonly Dictionary<string, List<PresetOption>> configureOptionViews = new Dictionary<string, List<PresetOption>>();
        readonly Dictionary<string, Rect> configureGroupHandleRows = new Dictionary<string, Rect>();
        readonly Dictionary<string, Rect> configureOptionHandleRows = new Dictionary<string, Rect>();
        readonly Dictionary<string, Rect> configureOptionContentRects = new Dictionary<string, Rect>();
        Action queuedConfigureChange;
        Action queuedConfigureAfterChange;
        string queuedConfigureLabel;
        float configureListWidth;
        readonly CombinationThumbnailCache thumbnails = new CombinationThumbnailCache();
        readonly CombinationFilterDivider filterDivider = new CombinationFilterDivider();
        CombinationPreviewStage previewStage;
        Stage previousStage;
        bool previewOpen, saveRegistered;
        double lastTick;
        static readonly string[] TabLabels = { "1. Configure", "2. Combinations", "3. Build & Publish" };
        static readonly UploadPlatform[] Platforms = AvatarPresetSettings.AllPlatforms;
        static readonly GUIContent[] GroupModeOptions =
        {
            new GUIContent("Single Selection", "Allows zero or one option in this group."),
            new GUIContent("Multiple Selection", "Allows zero or more options in this group.")
        };
        static GUIStyle groupNameFieldStyle;

        [MenuItem("Tools/Udon Works/Avatar Preset Uploader")]
        public static void Open() { var w = GetWindow<AvatarPresetUploaderWindow>(); w.titleContent = new GUIContent("Avatar Preset Uploader"); w.minSize = new Vector2(620, 440); }
        void OnEnable()
        {
            titleContent = new GUIContent("Avatar Preset Uploader");
            settings = LoadOrCreate();
            if (settings.PromoteAvailableSceneReferences())
            {
                EditorUtility.SetDirty(settings);
                ScheduleSave();
            }
            CombinationEngine.Reconcile(settings);
            RefreshConfigureListViews();
            RefreshPendingPresentation();
            Resume();
            lastTick = EditorApplication.timeSinceStartup;
            EditorApplication.update += Tick;
            Undo.undoRedoPerformed += OnUndoRedo;
            EditorSceneManager.sceneSaved += OnSceneSaved;
        }
        void OnDisable() { EditorApplication.update -= Tick; Undo.undoRedoPerformed -= OnUndoRedo; EditorSceneManager.sceneSaved -= OnSceneSaved; ClosePreview(); thumbnails.Dispose(); SaveNow(); }

        void OnSceneSaved(UnityEngine.SceneManagement.Scene scene)
        {
            if (!settings || !settings.HasPromotableSceneReferences(scene)) return;
            Undo.RecordObject(settings, "Promote saved scene references");
            settings.PromoteSceneReferences(scene);
            CombinationEngine.Reconcile(settings);
            RefreshConfigureListViews();
            EditorUtility.SetDirty(settings);
            ScheduleSave();
            Repaint();
        }

        void OnUndoRedo()
        {
            if (!settings) return;
            CombinationEngine.Reconcile(settings);
            CombinationEngine.SyncObsoleteUploads(settings);
            RefreshConfigureListViews();
            thumbnails.Invalidate();
            EditorUtility.SetDirty(settings);
            ScheduleSave();
            Repaint();
        }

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
            if (previewOpen && StageUtility.GetCurrentStage() != previewStage) ReleasePreviewAfterExternalNavigation();
            if (settings == null || !DemoPipeline.HasWork(settings)) return;
            var now = EditorApplication.timeSinceStartup; DemoPipeline.Tick(settings, Mathf.Clamp((float)(now - lastTick), 0, .25f)); lastTick = now;
            EditorUtility.SetDirty(settings); ScheduleSave(); Repaint();
        }
        void Save(string label) { Undo.SetCurrentGroupName(label); CombinationEngine.SyncObsoleteUploads(settings); EditorUtility.SetDirty(settings); ScheduleSave(); Repaint(); }
        internal void SavePopupEdit(string label) => Save(label);
        void ScheduleSave() { if (saveRegistered) return; EditorApplication.delayCall += SaveDelayed; saveRegistered = true; }
        void SaveDelayed() { saveRegistered = false; if (settings) AssetDatabase.SaveAssets(); }
        void SaveNow() { if (saveRegistered) { EditorApplication.delayCall -= SaveDelayed; saveRegistered = false; } if (settings) AssetDatabase.SaveAssets(); }

        void OnGUI()
        {
            EventType rawEventTypeAtEventStart = Event.current.rawType;
            int buttonAtEventStart = Event.current.button;
            Vector2 mousePositionAtEventStart = Event.current.mousePosition;
            CombinationNameField.BeginCombinationEvent();
            if (!settings) settings = LoadOrCreate();
            string focusedAtEventStart = GUI.GetNameOfFocusedControl();
            if (!string.IsNullOrEmpty(focusedAtEventStart) && focusedAtEventStart.StartsWith("CombinationName_", StringComparison.Ordinal))
                lastFocusedCombinationName = focusedAtEventStart;
            visibleCombinationNameControls.Clear();
            var oldTab = tab; GUILayout.Space(5);
            EditorGUILayout.HelpBox("Prototype — no actual uploads.", MessageType.Info);
            int pendingCount = settings.combinations.Count(x => x.wasPresent && x.decision == CombinationDecision.Pending);
            TabLabels[1] = "2. Combinations" + (pendingCount > 0 ? " (" + pendingCount + ")" : "");
            tab = GUILayout.Toolbar(tab, TabLabels, GUILayout.Height(26)); if (oldTab != tab && tab != 1) ClosePreview();
            if (oldTab == 1 && tab != 1) DrawHiddenCombinationNameField();
            if (tab == 0)
            {
                DrawConfigure();
                ConfigureNameField.FinishConfigureEvent();
            }
            else
            {
                EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
                EditorGUI.BeginChangeCheck();
                if (tab == 1) DrawCombinations(); else DrawPublish();
                if (EditorGUI.EndChangeCheck()) { CombinationEngine.SyncObsoleteUploads(settings); EditorUtility.SetDirty(settings); ScheduleSave(); }
                EditorGUILayout.EndVertical();
            }
            CombinationNameField.FinishCombinationEvent(focusedAtEventStart, rawEventTypeAtEventStart,
                buttonAtEventStart, mousePositionAtEventStart);
        }

        void DrawConfigure()
        {
            configureScroll = EditorGUILayout.BeginScrollView(configureScroll);
            EditorGUI.BeginChangeCheck();
            Rect sourceRect = EditorGUILayout.GetControlRect();
            Rect sourceFieldRect = EditorGUI.PrefixLabel(sourceRect, new GUIContent("Source Avatar"));
            var sourceNotice = ObjectReferencePresentation.Source(settings);
            var source = (GameObject)EditorGUI.ObjectField(sourceFieldRect, settings.AvatarRoot, typeof(GameObject), true);
            if (sourceNotice.state == ObjectReferenceState.Missing || sourceNotice.state == ObjectReferenceState.LostSessionOnly)
                GUI.Label(ObjectReferencePresentation.MissingLabelRect(sourceFieldRect), ObjectReferencePresentation.FieldLabel(sourceNotice, source), EditorStyles.objectField);
            if (EditorGUI.EndChangeCheck())
            {
                string reason = "";
                CommitObjectSelection("Set source avatar", () => AvatarPresetSettings.CanReferenceObject(source, out reason),
                    () => settings.SetAvatarRoot(source, out reason), () => reason);
            }
            DrawSourceReferenceNotice(sourceNotice);

            EditorGUILayout.Space(5);
            EditorGUILayout.LabelField("Feature Groups", EditorStyles.boldLabel);
            EnsureConfigureLists();
            configureListWidth = position.width - 22f;
            Rect groupListRect = GUILayoutUtility.GetRect(10, configureGroupList.GetHeight(), GUILayout.ExpandWidth(true));
            configureListWidth = groupListRect.width;
            configureGroupHandleRows.Clear();
            configureOptionHandleRows.Clear();
            configureOptionContentRects.Clear();
            // ReorderableList consumes left clicks across its whole list rect before its rows finish drawing.
            // Keep its input area on the native handle rails and draw row controls outside that area.
            configureGroupList.DoList(new Rect(groupListRect.x, groupListRect.y,
                ReorderableList.Defaults.dragHandleWidth, groupListRect.height));
            DrawConfigureContents(groupListRect);
            ApplyQueuedConfigureChange();
            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            if (GUILayout.Button("+ Group", EditorStyles.miniButton, GUILayout.Width(60)))
            {
                CommitConfiguration("Add group", () => settings.groups.Add(new FeatureGroup()));
                RefreshConfigureListViews();
            }
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.Space(8);
            EditorGUILayout.LabelField("Mutual Exclusions", EditorStyles.boldLabel);
            var labels = new List<string> { "(Choose option)" }; var ids = new List<string> { "" };
            foreach (var g in settings.groups) foreach (var o in g.options) { labels.Add(g.name + " / " + o.name); ids.Add(o.id); }
            if (settings.rules.Count == 0)
                EditorGUILayout.LabelField("No exclusion rules.", EditorStyles.miniLabel);
            for (int i = 0; i < settings.rules.Count; i++)
            {
                var rule = settings.rules[i]; EditorGUILayout.BeginHorizontal();
                int first = Mathf.Max(0, ids.IndexOf(rule.firstOptionId)), second = Mathf.Max(0, ids.IndexOf(rule.secondOptionId));
                int nextFirst = EditorGUILayout.Popup(first, labels.ToArray());
                int nextSecond = EditorGUILayout.Popup(second, labels.ToArray());
                if (nextFirst != first || nextSecond != second)
                    CommitConfiguration("Change exclusion", () => { rule.firstOptionId = ids[nextFirst]; rule.secondOptionId = ids[nextSecond]; });
                if (GUILayout.Button(new GUIContent("−", "Remove exclusion"), EditorStyles.miniButton, GUILayout.Width(22)))
                {
                    CommitConfiguration("Remove exclusion", () => settings.rules.Remove(rule));
                    EditorGUILayout.EndHorizontal(); break;
                }
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            using (new EditorGUI.DisabledScope(settings.groups.Sum(group => group.options.Count) < 2))
            {
                if (GUILayout.Button("+ Rule", EditorStyles.miniButton, GUILayout.Width(58)))
                {
                    var options = settings.groups.SelectMany(group => group.options).ToList();
                    CommitConfiguration("Add exclusion", () => settings.rules.Add(new ExclusionRule { name = "New exclusion", firstOptionId = options[0].id, secondOptionId = options[1].id }));
                }
            }
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndScrollView();
        }

        static string GroupModeLabel(GroupMode mode) { return GroupModeOptions[Mathf.Clamp((int)mode, 0, GroupModeOptions.Length - 1)].text; }

        void EnsureConfigureLists()
        {
            if (configureGroupList == null)
            {
                configureGroupView = new List<FeatureGroup>();
                configureGroupList = CreateGroupList(configureGroupView);
                RefreshConfigureListViews();
            }
        }

        void RefreshConfigureListViews()
        {
            if (settings == null) return;
            if (configureGroupView == null) configureGroupView = new List<FeatureGroup>();
            configureGroupView.Clear();
            configureGroupView.AddRange(settings.groups);

            var liveGroupIds = new HashSet<string>(settings.groups.Select(group => group.id));
            foreach (string staleId in configureOptionLists.Keys.Where(id => !liveGroupIds.Contains(id)).ToArray())
            {
                configureOptionLists.Remove(staleId);
                configureOptionViews.Remove(staleId);
            }
            foreach (var group in settings.groups)
            {
                ReorderableList list;
                List<PresetOption> view;
                if (!configureOptionLists.TryGetValue(group.id, out list))
                {
                    view = new List<PresetOption>();
                    configureOptionViews.Add(group.id, view);
                }
                else
                {
                    view = configureOptionViews[group.id];
                }
                view.Clear();
                view.AddRange(group.options);
                // Unity 2022.3 exposes no public ReorderableList cache invalidation API.
                // Recreate each keyed list after undo/reload or structural/height changes.
                configureOptionLists[group.id] = CreateOptionList(group.id, view);
            }
            configureGroupList = CreateGroupList(configureGroupView);
        }

        ReorderableList CreateGroupList(List<FeatureGroup> view)
        {
            var list = new ReorderableList(view, typeof(FeatureGroup), true, false, false, false);
            list.headerHeight = 3;
            list.footerHeight = 0;
            list.showDefaultBackground = false;
            list.elementHeightCallback = GroupElementHeight;
            list.drawElementBackgroundCallback = (rect, index, active, focused) => { };
            list.drawNoneElementCallback = rect => { };
            list.drawElementCallback = CaptureGroupHandleRow;
            list.onReorderCallbackWithDetails = (reordered, oldIndex, newIndex) =>
            {
                if (oldIndex != newIndex)
                    CommitConfiguration("Reorder group", () => ConfigureEditorActions.Move(settings.groups, oldIndex, newIndex));
            };
            return list;
        }

        ReorderableList CreateOptionList(string groupId, List<PresetOption> view)
        {
            var list = new ReorderableList(view, typeof(PresetOption), true, false, false, false);
            list.headerHeight = 3;
            list.footerHeight = 0;
            list.showDefaultBackground = false;
            list.elementHeightCallback = index =>
            {
                if (index < 0 || index >= view.Count) return EditorGUIUtility.singleLineHeight;
                var option = view[index];
                float noticeWidth = ConfigureListLayout.TargetNoticeWidth(configureListWidth - 18f);
                var targetNotices = option.targetIds.Select((id, targetIndex) =>
                    ObjectReferencePresentation.Target(settings, option, targetIndex)).ToList();
                var notices = targetNotices.Select(notice => ObjectReferencePresentation.HelpBoxHeight(notice, noticeWidth)).ToList();
                int clearCount = targetNotices.Count(notice => notice.canClear);
                return ConfigureListLayout.OptionHeight(EditorGUIUtility.singleLineHeight, EditorGUIUtility.standardVerticalSpacing,
                    option.targetIds.Count,
                    notices,
                    clearCount,
                    !collapsedConfigureOptions.Contains(option.id));
            };
            list.drawElementBackgroundCallback = (rect, index, active, focused) => { };
            list.drawElementCallback = (rect, index, active, focused) => CaptureOptionHandleRow(view, rect, index);
            list.onReorderCallbackWithDetails = (reordered, oldIndex, newIndex) =>
            {
                var group = settings.FindGroup(groupId);
                if (group != null && oldIndex != newIndex)
                    CommitConfiguration("Reorder option", () => ConfigureEditorActions.Move(group.options, oldIndex, newIndex));
            };
            return list;
        }

        float GroupElementHeight(int index)
        {
            if (configureGroupView == null || index < 0 || index >= configureGroupView.Count) return EditorGUIUtility.singleLineHeight;
            var group = configureGroupView[index];
            bool expanded = !collapsedConfigureGroups.Contains(group.id);
            float optionsHeight = expanded ? configureOptionLists[group.id].GetHeight() : 0f;
            return ConfigureListLayout.GroupHeight(EditorGUIUtility.singleLineHeight, EditorGUIUtility.standardVerticalSpacing,
                optionsHeight, expanded) + ConfigureListLayout.GroupInterItemGap;
        }

        void CaptureGroupHandleRow(Rect rect, int index, bool active, bool focused)
        {
            if (index < 0 || index >= configureGroupView.Count) return;
            var group = configureGroupView[index];
            configureGroupHandleRows[group.id] = rect;
        }

        void CaptureOptionHandleRow(List<PresetOption> view, Rect rect, int index)
        {
            if (index < 0 || index >= view.Count) return;
            configureOptionHandleRows[view[index].id] = rect;
        }

        void DrawConfigureContents(Rect listRect)
        {
            foreach (var group in configureGroupView)
            {
                Rect groupRow;
                if (!configureGroupHandleRows.TryGetValue(group.id, out groupRow)) continue;
                float rowHeight = GroupElementHeight(configureGroupView.IndexOf(group));
                var contentRect = new Rect(listRect.x + ReorderableList.Defaults.dragHandleWidth,
                    groupRow.y, listRect.width - ReorderableList.Defaults.dragHandleWidth, rowHeight);
                DrawGroupElementContent(contentRect, group);
            }

            foreach (var group in configureGroupView)
            {
                Rect optionsRect;
                if (!configureOptionContentRects.TryGetValue(group.id, out optionsRect)) continue;
                var optionsList = configureOptionLists[group.id];
                optionsList.DoList(new Rect(optionsRect.x, optionsRect.y,
                    ReorderableList.Defaults.dragHandleWidth, optionsList.GetHeight()));
            }

            foreach (var group in configureGroupView)
            {
                Rect optionsRect;
                if (!configureOptionContentRects.TryGetValue(group.id, out optionsRect)) continue;
                var view = configureOptionViews[group.id];
                foreach (var option in view)
                {
                    Rect optionRow;
                    if (!configureOptionHandleRows.TryGetValue(option.id, out optionRow)) continue;
                    var optionContentRect = new Rect(optionsRect.x + ReorderableList.Defaults.dragHandleWidth,
                        optionRow.y, optionsRect.width - ReorderableList.Defaults.dragHandleWidth - ReorderableList.Defaults.padding,
                        optionRow.height);
                    DrawOptionElementContent(group.id, view, optionContentRect, option);
                }
            }
        }

        void DrawGroupElementContent(Rect rect, FeatureGroup group)
        {
            float line = EditorGUIUtility.singleLineHeight;
            float spacing = EditorGUIUtility.standardVerticalSpacing;
            bool expanded = !collapsedConfigureGroups.Contains(group.id);
            var optionsList = configureOptionLists[group.id];
            float optionsHeight = expanded ? optionsList.GetHeight() : 0f;
            float contentHeight = ConfigureListLayout.GroupHeight(line, spacing, optionsHeight, expanded);
            var box = new Rect(rect.x, rect.y, rect.width, contentHeight);
            ConfigureNameField.DrawGroupBoundary(box);

            float x = box.x + 6;
            float y = box.y + ConfigureListLayout.GroupVerticalInset;
            bool nextExpanded = EditorGUI.Foldout(new Rect(x, y, 14, line), expanded, GUIContent.none, true);
            if (nextExpanded != expanded)
            {
                if (nextExpanded) collapsedConfigureGroups.Remove(group.id); else collapsedConfigureGroups.Add(group.id);
                RebuildConfigureGroupList();
            }
            x += 17;
            if (groupNameFieldStyle == null)
                groupNameFieldStyle = new GUIStyle(EditorStyles.textField) { fontStyle = FontStyle.Bold };
            float removeWidth = 22;
            float modeWidth = Mathf.Clamp(box.width * .31f, 112f, 190f);
            var removeRect = new Rect(box.xMax - 6 - removeWidth, y, removeWidth, line);
            var modeRect = new Rect(removeRect.x - spacing - modeWidth, y, modeWidth, line);
            var nameRect = new Rect(x, y, Mathf.Max(60, modeRect.x - spacing - x), line);
            string nextName = ConfigureNameField.Draw(nameRect, "ConfigureGroupName_" + group.id, group.name, groupNameFieldStyle);
            if (!string.Equals(nextName, group.name, StringComparison.Ordinal))
                CommitConfiguration("Rename group", () => group.name = nextName);
            int nextMode = EditorGUI.Popup(modeRect, (int)group.mode, GroupModeOptions);
            if (nextMode != (int)group.mode)
                CommitConfiguration("Change group selection mode", () => group.mode = (GroupMode)nextMode);
            if (GUI.Button(removeRect, new GUIContent("−", "Remove group"), EditorStyles.miniButton))
                QueueConfigureChange("Remove group", () => settings.groups.Remove(group), () =>
                {
                    collapsedConfigureGroups.Remove(group.id);
                    collapsedConfigureOptions.RemoveWhere(id => group.options.Any(option => option.id == id));
                });
            if (!expanded) return;

            float optionsX = box.x + 12;
            float optionsY = y + line + spacing;
            var optionsRect = new Rect(optionsX, optionsY, box.xMax - 6 - optionsX, optionsHeight);
            configureOptionContentRects[group.id] = optionsRect;

            float addX = optionsX + ReorderableList.Defaults.dragHandleWidth + 17;
            var addOptionRect = new Rect(addX, optionsRect.yMax + spacing,
                Mathf.Min(68, Mathf.Max(52, optionsRect.width - (addX - optionsX))), line);
            if (GUI.Button(addOptionRect, "+ Option", EditorStyles.miniButton))
                QueueConfigureChange("Add option", () => group.options.Add(new PresetOption()));
        }

        void DrawOptionElementContent(string groupId, List<PresetOption> view, Rect rect, PresetOption option)
        {
            float line = EditorGUIUtility.singleLineHeight;
            float spacing = EditorGUIUtility.standardVerticalSpacing;
            bool expanded = !collapsedConfigureOptions.Contains(option.id);
            float x = rect.x;
            float y = rect.y;
            bool nextExpanded = EditorGUI.Foldout(new Rect(x, y, 14, line), expanded, GUIContent.none, true);
            if (nextExpanded != expanded)
            {
                if (nextExpanded) collapsedConfigureOptions.Remove(option.id); else collapsedConfigureOptions.Add(option.id);
                RebuildConfigureOptionList(groupId);
            }
            x += 17;
            float removeWidth = 22;
            var removeRect = new Rect(rect.xMax - removeWidth, y, removeWidth, line);
            var targetCountRect = new Rect(removeRect.x - spacing - 58, y, 58, line);
            var nameRect = new Rect(x, y, Mathf.Max(60, targetCountRect.x - spacing - x), line);
            string nextName = ConfigureNameField.Draw(nameRect, "ConfigureOptionName_" + option.id, option.name);
            if (!string.Equals(nextName, option.name, StringComparison.Ordinal))
                CommitConfiguration("Rename option", () => option.name = nextName);
            EditorGUI.LabelField(targetCountRect, option.targetIds.Count + (option.targetIds.Count == 1 ? " target" : " targets"), EditorStyles.miniLabel);
            if (GUI.Button(removeRect, new GUIContent("−", "Remove option"), EditorStyles.miniButton))
                QueueConfigureChange("Remove option", () => settings.FindGroup(groupId).options.Remove(option), () => collapsedConfigureOptions.Remove(option.id));
            if (!expanded) return;

            float targetIndent = 36f;
            float targetY = y + line + spacing;
            for (int targetIndex = 0; targetIndex < option.targetIds.Count; targetIndex++)
            {
                int capturedTargetIndex = targetIndex;
                var targetRect = new Rect(rect.x + targetIndent, targetY, Mathf.Max(40, rect.width - targetIndent - removeWidth - spacing), line);
                var removeTargetRect = new Rect(rect.xMax - removeWidth, targetY, removeWidth, line);
                GameObject before = settings.GetOptionTarget(option, targetIndex);
                EditorGUI.BeginChangeCheck();
                ObjectReferenceNotice notice = ObjectReferencePresentation.Target(settings, option, targetIndex);
                var after = (GameObject)EditorGUI.ObjectField(targetRect, before, typeof(GameObject), true);
                if (notice.state == ObjectReferenceState.Missing || notice.state == ObjectReferenceState.LostSessionOnly)
                    GUI.Label(ObjectReferencePresentation.MissingLabelRect(targetRect), ObjectReferencePresentation.FieldLabel(notice, after), EditorStyles.objectField);
                if (EditorGUI.EndChangeCheck())
                {
                    string reason = "";
                    CommitObjectSelection("Set option target", () => settings.CanSetOptionTarget(option, capturedTargetIndex, after, out reason),
                        () => settings.SetOptionTarget(option, capturedTargetIndex, after, out reason), () => reason);
                }
                targetY += line + spacing;
                if (notice.visible)
                {
                    float noticeWidth = ConfigureListLayout.TargetNoticeWidth(rect.width);
                    float noticeHeight = ObjectReferencePresentation.HelpBoxHeight(notice, noticeWidth);
                    EditorGUI.HelpBox(new Rect(rect.x + targetIndent, targetY, noticeWidth, noticeHeight), notice.message, notice.messageType);
                    targetY += noticeHeight + spacing;
                    if (notice.canClear && GUI.Button(new Rect(rect.xMax - 48f, targetY, 48f, line), "Clear", EditorStyles.miniButton))
                        QueueConfigureChange("Clear unresolved target", () => settings.SetOptionTarget(option, capturedTargetIndex, null, out _),
                            () => thumbnails.Invalidate());
                    if (notice.canClear) targetY += line + spacing;
                }
                if (GUI.Button(removeTargetRect, new GUIContent("−", "Remove target"), EditorStyles.miniButton))
                    QueueConfigureChange("Remove target", () => settings.RemoveOptionTarget(option, capturedTargetIndex));
            }
            var addTargetRect = new Rect(rect.x + targetIndent, targetY, 68, line);
            if (GUI.Button(addTargetRect, "+ Target", EditorStyles.miniButton))
                QueueConfigureChange("Add target", () => option.targetIds.Add(""));
        }

        void RebuildConfigureGroupList()
        {
            int selectedIndex = configureGroupList.selectedIndices.Count == 0 ? -1 : configureGroupList.index;
            configureGroupList = CreateGroupList(configureGroupView);
            if (selectedIndex >= 0 && selectedIndex < configureGroupView.Count) configureGroupList.index = selectedIndex;
            Repaint();
        }

        void RebuildConfigureOptionList(string groupId)
        {
            List<PresetOption> view;
            if (!configureOptionViews.TryGetValue(groupId, out view)) return;
            var list = CreateOptionList(groupId, view);
            configureOptionLists[groupId] = list;
            RebuildConfigureGroupList();
            Repaint();
        }

        void QueueConfigureChange(string label, Action change, Action afterChange = null)
        {
            // Apply structural edits after both nested lists have finished iterating their current views.
            queuedConfigureLabel = label;
            queuedConfigureChange = change;
            queuedConfigureAfterChange = afterChange;
        }

        void ApplyQueuedConfigureChange()
        {
            if (queuedConfigureChange == null) return;
            Action change = queuedConfigureChange;
            Action afterChange = queuedConfigureAfterChange;
            string label = queuedConfigureLabel;
            queuedConfigureChange = null;
            queuedConfigureAfterChange = null;
            queuedConfigureLabel = null;
            CommitConfiguration(label, change);
            if (afterChange != null) afterChange();
            RefreshConfigureListViews();
        }

        void CommitConfiguration(string label, Action change)
        {
            ConfigureEditorActions.Commit(settings, label, change);
            settings.PruneTransientReferences();
            ScheduleSave();
            Repaint();
        }

        void CommitObjectSelection(string label, Func<bool> canChange, Func<bool> change, Func<string> getFailureReason)
        {
            if (!canChange())
            {
                string reason = getFailureReason();
                ShowNotification(new GUIContent(string.IsNullOrEmpty(reason)
                    ? "Selection was not saved. The previous reference was kept."
                    : reason + " The previous reference was kept."));
                return;
            }
            bool accepted = false;
            CommitConfiguration(label, () => accepted = change());
            if (!accepted)
            {
                string reason = getFailureReason();
                ShowNotification(new GUIContent(string.IsNullOrEmpty(reason)
                    ? "Selection was not saved. The previous reference was kept."
                    : reason + " The previous reference was kept."));
            }
            else
            {
                thumbnails.Invalidate();
                RefreshConfigureListViews();
            }
        }

        void DrawSourceReferenceNotice(ObjectReferenceNotice notice)
        {
            if (!notice.visible) return;
            float height = ObjectReferencePresentation.HelpBoxHeight(notice, position.width - 24f);
            EditorGUI.HelpBox(EditorGUILayout.GetControlRect(false, height, EditorStyles.helpBox), notice.message, notice.messageType);
            if (!notice.canClear) return;
            Rect clearRow = EditorGUILayout.GetControlRect(false, EditorGUIUtility.singleLineHeight);
            var clearRect = new Rect(clearRow.xMax - 48f, clearRow.y, 48f, clearRow.height);
            if (GUI.Button(clearRect, "Clear", EditorStyles.miniButton))
                CommitObjectSelection("Clear source avatar", () => true,
                    () => settings.SetAvatarRoot(null, out _), () => "");
        }

        void DrawCombinations()
        {
            RefreshPendingPresentation();
            float filterWidth = PrototypeLayout.CombinationFilterPanelWidth(position.width, settings.filtersExpanded,
                settings.filterPanePreferredWidthRatio);
            PrototypeLayout.DrawCombinationBody(
                () => DrawFilters(filterWidth),
                DrawFilterDivider,
                () => DrawCards(filterWidth));
            if (requestedInfoPopup != null)
            {
                var popupRecord = requestedInfoPopup;
                requestedInfoPopup = null;
                EditorApplication.delayCall += () =>
                {
                    if (this == null || settings == null || settings.FindCombination(popupRecord.id) == null) return;
                    PopupWindow.Show(infoPopupAnchor, new CombinationInfoPopup(settings, popupRecord.id, this));
                };
            }
        }

        void DrawFilterDivider(Rect rect)
        {
            if (!filterDivider.Draw(rect, position.width, ref settings.filterPanePreferredWidthRatio,
                settings.filtersExpanded)) return;
            EditorUtility.SetDirty(settings);
            ScheduleSave();
            Repaint();
        }

        internal void OpenConfigure()
        {
            ClosePreview();
            tab = 0;
            Repaint();
        }
        void DrawFilters(float filterWidth)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox, GUILayout.Width(filterWidth), GUILayout.ExpandHeight(true));
            bool filtersExpandedAtEventStart = settings.filtersExpanded;
            settings.filtersExpanded = EditorGUILayout.Foldout(filtersExpandedAtEventStart,
                filtersExpandedAtEventStart ? "Filters" : "F", true, EditorStyles.boldLabel);
            if (filtersExpandedAtEventStart)
            {
                float scrollbarGutter = PrototypeLayout.ScrollbarGutter(GUI.skin.verticalScrollbar, 16f);
                float filterContentWidth = PrototypeLayout.CombinationFilterContentWidth(
                    filterWidth, EditorStyles.helpBox.padding.horizontal, scrollbarGutter);
                float scrollWidth = filterContentWidth + scrollbarGutter;
                filterScroll.x = 0f;
                filterScroll = EditorGUILayout.BeginScrollView(filterScroll, false, false,
                    GUILayout.Width(scrollWidth), GUILayout.ExpandHeight(true));
                CombinationFilterMode modeAtEventStart = settings.filterMode;
                settings.filterMode = (CombinationFilterMode)GUILayout.Toolbar((int)modeAtEventStart,
                    new[] { "Name", "Options" }, EditorStyles.toolbarButton,
                    GUILayout.Width(filterContentWidth), GUILayout.Height(22f));
                EditorGUILayout.BeginHorizontal(GUILayout.Width(filterContentWidth));
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(new GUIContent("Reset all", "Clear every Combinations filter"),
                    EditorStyles.miniButton, GUILayout.Width(Mathf.Min(76f, filterContentWidth)))) ResetFilters();
                EditorGUILayout.EndHorizontal();

                if (modeAtEventStart == CombinationFilterMode.SearchByName)
                {
                    GUILayout.Label("Name", EditorStyles.miniLabel, GUILayout.Width(filterContentWidth));
                    settings.search = EditorGUILayout.TextField(settings.search, GUILayout.Width(filterContentWidth));
                }
                else if (modeAtEventStart == CombinationFilterMode.FilterByOptions)
                {
                    foreach (var group in settings.groups)
                    {
                        if (group == null || group.options == null) continue;
                        DrawOptionGroupFilter(group, filterContentWidth);
                    }
                    bool hasMultipleAllowedGroups = settings.groups.Any(g => g != null && g.mode == GroupMode.MultipleAllowed);
                    if (PrototypeLayout.ShowAdvancedCombinationMatching(modeAtEventStart, hasMultipleAllowedGroups))
                    {
                        bool advancedMatchingExpandedAtEventStart = settings.advancedMatchingExpanded;
                        settings.advancedMatchingExpanded = EditorGUILayout.Foldout(advancedMatchingExpandedAtEventStart,
                            "Advanced matching", true);
                        if (advancedMatchingExpandedAtEventStart)
                            foreach (var group in settings.groups.Where(g => g != null && g.mode == GroupMode.MultipleAllowed))
                            {
                                string label = group.name + " · Match all";
                                string tooltip = group.name + " · " + GroupModeLabel(group.mode) + ": Match all included options";
                                Rect matchRect = GUILayoutUtility.GetRect(filterContentWidth, filterContentWidth,
                                    EditorGUIUtility.singleLineHeight, EditorGUIUtility.singleLineHeight,
                                    GUILayout.Width(filterContentWidth));
                                SetGroupMatchAll(group.id, GUI.Toggle(matchRect, GetGroupMatchAll(group.id),
                                    new GUIContent(PrototypeLayout.FitFilterLabel(label, EditorStyles.toggle, matchRect.width), tooltip),
                                    EditorStyles.toggle));
                            }
                    }
                }
                DrawSharedFilters(filterContentWidth);
                bool advancedFiltersExpandedAtEventStart = settings.advancedFiltersExpanded;
                settings.advancedFiltersExpanded = EditorGUILayout.Foldout(advancedFiltersExpandedAtEventStart,
                    "Advanced filters", true);
                if (advancedFiltersExpandedAtEventStart)
                    settings.uploadFilter = DrawFilterPopup("Freshness / execution", settings.uploadFilter,
                        new[] { "Any", "Not latest", "Latest", "Failed" }, filterContentWidth);
                EditorGUILayout.EndScrollView();
            }
            EditorGUILayout.EndVertical();
        }

        void DrawOptionGroupFilter(FeatureGroup group, float width)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox, GUILayout.Width(width));
            float innerWidth = Mathf.Max(1f, width - EditorStyles.helpBox.padding.horizontal);
            float lineHeight = EditorGUIUtility.singleLineHeight;
            Rect headerRect = GUILayoutUtility.GetRect(innerWidth, innerWidth, lineHeight, lineHeight,
                GUILayout.Width(innerWidth));
            bool open = settings.expandedFilters.Contains(group.id);
            int activeConditions = CountActiveOptionFilters(group);
            string groupTitle = group.name + " · " + GroupModeLabel(group.mode) + " (" + activeConditions +
                (activeConditions == 1 ? " condition)" : " conditions)");
            string groupTooltip = groupTitle;
            Rect foldoutRect = new Rect(headerRect.x, headerRect.y, Mathf.Max(1f, headerRect.width - 24f), headerRect.height);
            bool next = EditorGUI.Foldout(foldoutRect, open,
                new GUIContent(PrototypeLayout.FitFilterLabel(groupTitle, EditorStyles.foldout, foldoutRect.width), groupTooltip), true);
            if (next != open)
            {
                if (next) settings.expandedFilters.Add(group.id);
                else settings.expandedFilters.Remove(group.id);
            }
            Rect menuRect = new Rect(headerRect.xMax - 22f, headerRect.y, 22f, headerRect.height);
            if (GUI.Button(menuRect, new GUIContent("...", "Group filter actions"), EditorStyles.miniButton))
                GroupFilterMenu(group);
            if (open)
            {
                if (!showAllGroups.ContainsKey(group.id)) showAllGroups[group.id] = false;
                bool expanded = showAllGroups[group.id];
                int limit = expanded ? group.options.Count : Math.Min(5, group.options.Count);
                string optionQuery = "";
                if (expanded)
                {
                    groupSearch.TryGetValue(group.id, out optionQuery);
                    GUILayout.Label("Search options", EditorStyles.miniLabel, GUILayout.Width(innerWidth));
                    groupSearch[group.id] = EditorGUILayout.TextField(optionQuery ?? "", GUILayout.Width(innerWidth));
                }
                for (int i = 0; i < group.options.Count && (expanded || i < limit); i++)
                {
                    var option = group.options[i];
                    if (option == null || expanded && !string.IsNullOrEmpty(optionQuery) &&
                        option.name.IndexOf(optionQuery, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    var state = GetOptionFilter(option.id);
                    string mark = state == FilterChoice.Include ? "✓" : state == FilterChoice.Exclude ? "⊖" : "—";
                    Color previousColor = GUI.color;
                    if (state == FilterChoice.Exclude) GUI.color = previousColor * new Color(.7f, .7f, .7f, 1f);
                    Rect optionRect = GUILayoutUtility.GetRect(innerWidth, innerWidth, lineHeight, lineHeight,
                        GUILayout.Width(innerWidth));
                    bool changed = GUI.Button(optionRect,
                        new GUIContent(PrototypeLayout.FitFilterLabel(mark + "   " + option.name, EditorStyles.miniButton, optionRect.width),
                            "Cycle Include → Exclude → Ignore · " + option.name),
                        EditorStyles.miniButton);
                    GUI.color = previousColor;
                    if (state == FilterChoice.Exclude)
                    {
                        float markWidth = EditorStyles.miniButton.CalcSize(new GUIContent(mark + "   ")).x;
                        float textWidth = EditorStyles.miniButton.CalcSize(new GUIContent(option.name)).x;
                        float x = Mathf.Min(optionRect.xMax - 2f,
                            optionRect.x + EditorStyles.miniButton.padding.left + markWidth);
                        float underlineWidth = Mathf.Max(0f, Mathf.Min(textWidth,
                            optionRect.xMax - x - EditorStyles.miniButton.padding.right));
                        if (underlineWidth > 0f)
                            EditorGUI.DrawRect(new Rect(x, optionRect.center.y, underlineWidth, 1f),
                                new Color(.55f, .55f, .55f, 1f));
                    }
                    if (changed) SetOptionFilter(option.id,
                        state == FilterChoice.Ignore ? FilterChoice.Include :
                        state == FilterChoice.Include ? FilterChoice.Exclude : FilterChoice.Ignore);
                }
                if (!expanded && group.options.Count > 5 && GUILayout.Button("Show all (" + group.options.Count + ")",
                    EditorStyles.miniButton, GUILayout.Width(innerWidth))) showAllGroups[group.id] = true;
            }
            EditorGUILayout.EndVertical();
        }

        int CountActiveOptionFilters(FeatureGroup group)
        {
            return settings.optionFilters.Count(x => x != null && x.choice != FilterChoice.Ignore &&
                group.options.Any(o => o != null && o.id == x.optionId));
        }

        void DrawSharedFilters(float width)
        {
            settings.decisionFilter = DrawFilterPopup("Decision", settings.decisionFilter,
                new[] { "Any", "Pending", "Enabled", "Disabled" }, width);
            settings.pendingHistoryFilter = DrawFilterPopup("Pending history", settings.pendingHistoryFilter,
                new[] { "Any", "New pending", "Reappeared" }, width);
        }

        static int DrawFilterPopup(string label, int value, string[] choices, float width)
        {
            GUILayout.Label(label, EditorStyles.miniLabel, GUILayout.Width(width));
            int selected = EditorGUILayout.Popup(Mathf.Clamp(value + 1, 0, choices.Length - 1), choices,
                GUILayout.Width(width));
            return selected - 1;
        }

        FilterChoice GetOptionFilter(string id) { var x = settings.optionFilters.Find(v => v != null && v.optionId == id); return x == null ? FilterChoice.Ignore : x.choice; }
        void SetOptionFilter(string id, FilterChoice value) { var x = settings.optionFilters.Find(v => v != null && v.optionId == id); if (x == null) settings.optionFilters.Add(new OptionFilterState { optionId = id, choice = value }); else x.choice = value; }
        bool GetGroupMatchAll(string id) { var x = settings.groupMatches.Find(v => v != null && v.groupId == id); return x != null && x.matchAll; }
        void SetGroupMatchAll(string id, bool value) { var x = settings.groupMatches.Find(v => v != null && v.groupId == id); if (x == null) settings.groupMatches.Add(new GroupMatchState { groupId = id, matchAll = value }); else x.matchAll = value; }
        void ResetGroupFilters(FeatureGroup g) { var ids = new HashSet<string>(g.options.Where(x => x != null).Select(x => x.id)); settings.optionFilters.RemoveAll(x => x == null || ids.Contains(x.optionId)); }
        void GroupFilterMenu(FeatureGroup group) { var menu = new GenericMenu(); menu.AddItem(new GUIContent("Reset filters", "Reset filters in this group"), false, () => { ResetGroupFilters(group); Save("Reset group filters"); }); menu.ShowAsContext(); }
        void ResetFilters() { settings.optionFilters.Clear(); settings.groupMatches.Clear(); settings.search = ""; settings.decisionFilter = settings.uploadFilter = settings.pendingHistoryFilter = -1; Save("Reset all filters"); }
        List<CombinationRecord> Visible() { return CombinationFilterEngine.Filter(settings); }
        void RefreshPendingPresentation()
        {
            bool changed = CombinationFilterEngine.UpdatePendingReviewPresentation(settings);
            if (changed) { EditorUtility.SetDirty(settings); ScheduleSave(); }
        }
        const float CombinationCardMinimumWidth = 140f;
        const float CombinationCardMaximumWidth = 200f;
        const float CombinationCardGap = 6f;
        const float PendingHeaderHeight = 26f;
        const float PendingEmptyHeight = 28f;
        const float RegularHeaderHeight = 26f;
        internal const string NoSourceAvatarHelpMessage = "Set a source avatar in Configure to generate previews.";

        void DrawCards(float filterWidth)
        {
            var filtered = Visible();
            var pending = CombinationFilterEngine.PendingReview(filtered);
            var regular = CombinationFilterEngine.Regular(filtered, settings.includePending);
            int allPendingCount = settings.combinations.Count(x => x.wasPresent && x.decision == CombinationDecision.Pending);
            bool pendingExpandedAtEventStart = settings.pendingReviewExpanded;
            string emptyMessage = filtered.Count == 0 ? "No combinations match these filters." : "No confirmed combinations match these filters.";
            float estimatedPaneWidth = Mathf.Max(0f, position.width - filterWidth -
                PrototypeLayout.CombinationFilterDividerWidth - 30f);
            string resultSummary = CombinationResultSummary(filtered);
            float resultSummaryWidth = EditorStyles.boldLabel.CalcSize(new GUIContent(resultSummary)).x;

            EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            if (PrototypeLayout.WrapCombinationHeader(estimatedPaneWidth, resultSummaryWidth, 104f))
            {
                EditorGUILayout.LabelField(resultSummary, EditorStyles.wordWrappedLabel, GUILayout.ExpandWidth(true));
                if (GUILayout.Button("Bulk actions", EditorStyles.miniButton, GUILayout.Width(104f))) EnabledMenu();
            }
            else
            {
                EditorGUILayout.BeginHorizontal();
                GUILayout.Label(resultSummary, EditorStyles.boldLabel, GUILayout.MinWidth(resultSummaryWidth), GUILayout.ExpandWidth(true));
                if (GUILayout.Button("Bulk actions", EditorStyles.miniButton, GUILayout.Width(104f))) EnabledMenu();
                EditorGUILayout.EndHorizontal();
            }
            if (!settings.AvatarRoot)
                DrawSourceAvatarHelpBox(estimatedPaneWidth);

            Rect viewport = GUILayoutUtility.GetRect(0f, 0f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            float scrollbarGutter = PrototypeLayout.ScrollbarGutter(GUI.skin.verticalScrollbar, 16f);
            float contentWidth = PrototypeLayout.CombinationViewportContentWidth(viewport.width, scrollbarGutter);
            int columns = PrototypeLayout.GridColumnCount(contentWidth, CombinationCardMinimumWidth,
                CombinationCardMaximumWidth, CombinationCardGap);
            float cardWidth = PrototypeLayout.GridCardWidth(contentWidth, columns, CombinationCardGap);
            bool showPendingHeader = allPendingCount > 0;
            bool showPendingEmpty = showPendingHeader && pendingExpandedAtEventStart && pending.Count == 0;
            float pendingGridWidth = PrototypeLayout.PendingReviewInnerWidth(contentWidth);
            int pendingColumns = PrototypeLayout.GridColumnCount(pendingGridWidth, CombinationCardMinimumWidth,
                CombinationCardMaximumWidth, CombinationCardGap);
            float pendingCardWidth = PrototypeLayout.GridCardWidth(pendingGridWidth, pendingColumns, CombinationCardGap);
            float[] pendingRowHeights = pendingExpandedAtEventStart
                ? BuildCardRowHeights(pending, pendingColumns, pendingCardWidth) : Array.Empty<float>();
            float[] regularRowHeights = BuildCardRowHeights(regular, columns, cardWidth);
            float pendingCardsTop = showPendingHeader
                ? PrototypeLayout.PendingReviewPadding + PendingHeaderHeight + 4f : 0f;
            float pendingCardsHeight = PrototypeLayout.GridRowsHeight(pendingRowHeights);
            float pendingPanelHeight = PrototypeLayout.PendingReviewPanelHeight(showPendingHeader,
                pendingExpandedAtEventStart, pendingRowHeights.Length > 0, pendingCardsHeight,
                showPendingEmpty, PendingHeaderHeight, PendingEmptyHeight);
            float regularTop = PrototypeLayout.PendingReviewRegularTop(showPendingHeader, pendingPanelHeight);
            float regularHeight = regularRowHeights.Length > 0
                ? PrototypeLayout.GridRowsHeight(regularRowHeights) : PendingEmptyHeight;
            float regularCardsTop = regularTop + RegularHeaderHeight + 4f;
            float contentHeight = regularCardsTop + regularHeight;
            combinationsScroll = PrototypeLayout.DrawCombinationViewport(combinationsScroll, viewport, contentHeight,
                scrollbarGutter,
                (drawnViewport, scrollPosition) =>
                {
                    if (showPendingHeader)
                    {
                        DrawPendingReviewPanel(contentWidth, pendingPanelHeight);
                        Rect headerRect = new Rect(PrototypeLayout.PendingReviewContentOffset,
                            PrototypeLayout.PendingReviewPadding,
                            pendingGridWidth, PendingHeaderHeight);
                        Rect actionRect = new Rect(Mathf.Max(headerRect.x, headerRect.xMax - 102f), headerRect.y + 2f,
                            Mathf.Min(100f, headerRect.width), PendingHeaderHeight - 4f);
                        Rect foldoutRect = new Rect(headerRect.x, headerRect.y,
                            Mathf.Max(1f, actionRect.x - headerRect.x - 4f), PendingHeaderHeight);
                        settings.pendingReviewExpanded = EditorGUI.Foldout(foldoutRect, pendingExpandedAtEventStart,
                            "Pending Review (" + pending.Count + ")", true, EditorStyles.foldoutHeader);
                        using (new EditorGUI.DisabledScope(pending.Count == 0))
                            if (GUI.Button(actionRect, "Pending actions", EditorStyles.miniButton)) PendingMenu(filtered, pending);
                    }
                    if (pendingRowHeights.Length > 0)
                        DrawCardRows(pending, "No pending combinations match these filters.", drawnViewport,
                            scrollPosition, pendingColumns, pendingCardWidth, pendingCardsTop, "pending", pendingRowHeights,
                            PrototypeLayout.PendingReviewContentOffset);
                    else if (showPendingEmpty)
                        GUI.Label(new Rect(PrototypeLayout.PendingReviewContentOffset,
                            PrototypeLayout.PendingReviewPadding + PendingHeaderHeight + 4f,
                            pendingGridWidth, PendingEmptyHeight),
                            "No pending combinations match these filters.", EditorStyles.miniLabel);
                    DrawRegularHeader(regularTop, contentWidth, regular.Count);
                    DrawCardRows(regular, emptyMessage, drawnViewport, scrollPosition, columns,
                        cardWidth, regularCardsTop, "regular", regularRowHeights);
                });
            DrawHiddenCombinationNameField();
            EditorGUILayout.EndVertical();
        }

        static void DrawPendingReviewPanel(float contentWidth, float panelHeight)
        {
            var panelRect = new Rect(6f, 0f, Mathf.Max(1f, contentWidth - 12f), panelHeight);
            bool proSkin = EditorGUIUtility.isProSkin;
            Color fill = proSkin ? new Color(.42f, .25f, .07f, .20f) : new Color(.98f, .72f, .28f, .18f);
            Color border = proSkin ? new Color(.95f, .62f, .20f, .78f) : new Color(.62f, .35f, .05f, .82f);
            EditorGUI.DrawRect(panelRect, fill);
            EditorGUI.DrawRect(new Rect(panelRect.x, panelRect.y, panelRect.width, 1f), border);
            EditorGUI.DrawRect(new Rect(panelRect.x, panelRect.yMax - 1f, panelRect.width, 1f), border);
            EditorGUI.DrawRect(new Rect(panelRect.x, panelRect.y, 1f, panelRect.height), border);
            EditorGUI.DrawRect(new Rect(panelRect.xMax - 1f, panelRect.y, 1f, panelRect.height), border);
        }

        void DrawSourceAvatarHelpBox(float estimatedPaneWidth)
        {
            const float buttonWidth = 112f;
            float helpWidth = Mathf.Max(1f, estimatedPaneWidth - buttonWidth - 6f);
            float helpHeight = Mathf.Max(40f,
                EditorStyles.helpBox.CalcHeight(new GUIContent(NoSourceAvatarHelpMessage), helpWidth));
            Rect row = EditorGUILayout.GetControlRect(false, helpHeight, GUILayout.ExpandWidth(true));
            float actualButtonWidth = Mathf.Min(buttonWidth, Mathf.Max(82f, row.width * .36f));
            Rect helpRect = new Rect(row.x, row.y, Mathf.Max(1f, row.width - actualButtonWidth - 6f), row.height);
            Rect buttonRect = new Rect(helpRect.xMax + 6f, row.y + Mathf.Max(0f, (row.height - 24f) * .5f),
                actualButtonWidth, 24f);
            EditorGUI.HelpBox(helpRect, NoSourceAvatarHelpMessage, MessageType.Warning);
            if (GUI.Button(buttonRect, "Open Configure", EditorStyles.miniButton)) OpenConfigure();
        }

        void DrawRegularHeader(float top, float contentWidth, int regularCount)
        {
            Rect headerRect = new Rect(6f, top, Mathf.Max(1f, contentWidth - 12f), RegularHeaderHeight);
            const float includeWidth = 174f;
            float toggleWidth = Mathf.Min(includeWidth, Mathf.Max(128f, headerRect.width * .48f));
            Rect labelRect = new Rect(headerRect.x, headerRect.y,
                Mathf.Max(1f, headerRect.width - toggleWidth - 4f), headerRect.height);
            Rect toggleRect = new Rect(labelRect.xMax + 4f, headerRect.y,
                Mathf.Min(toggleWidth, Mathf.Max(1f, headerRect.xMax - labelRect.xMax - 4f)), headerRect.height);
            EditorGUI.LabelField(labelRect, RegularHeaderLabel(regularCount), EditorStyles.boldLabel);
            settings.includePending = EditorGUI.ToggleLeft(toggleRect, "Include pending", settings.includePending);
        }

        internal static string RegularHeaderLabel(int regularCount) => "All Combinations (" + regularCount + ")";

        internal static bool CardNameResetVisible(bool hasNameOverride, bool editingName) =>
            hasNameOverride || editingName;

        internal static string CombinationResultSummary(IList<CombinationRecord> filtered)
        {
            int pending = filtered.Count(combination => combination.decision == CombinationDecision.Pending);
            int enabled = filtered.Count(combination => combination.decision == CombinationDecision.Enabled);
            int disabled = filtered.Count(combination => combination.decision == CombinationDecision.Disabled);
            return filtered.Count + " matching | " + pending + " pending | " + enabled + " enabled | " + disabled + " disabled";
        }

        void DrawCardRows(List<CombinationRecord> cards, string emptyMessage, Rect viewport,
            Vector2 scrollPosition, int columns, float cardWidth, float top, string listKey, float[] rowHeights,
            float leftOffset = 0f)
        {
            float contentWidth = PrototypeLayout.CombinationViewportContentWidth(viewport.width,
                PrototypeLayout.ScrollbarGutter(GUI.skin.verticalScrollbar, 16f));
            if (cards.Count == 0)
            {
                GUI.Label(new Rect(6f, top + 5f, Mathf.Max(100f, contentWidth - 24f), 24f), emptyMessage,
                    EditorStyles.miniLabel);
                return;
            }
            var rows = PrototypeLayout.VisibleGridRows(scrollPosition.y - top, viewport.height, rowHeights);
            for (int row = rows.x; row < rows.y; row++)
            {
                float rowTop = top + PrototypeLayout.GridRowTop(rowHeights, row);
                float rowCardHeight = Mathf.Max(1f, rowHeights[row] - CombinationCardGap);
                for (int column = 0; column < columns && row * columns + column < cards.Count; column++)
                {
                    DrawCard(cards[row * columns + column],
                        new Rect(leftOffset + column * (cardWidth + CombinationCardGap), rowTop,
                            cardWidth, rowCardHeight), listKey);
                }
            }
        }

        float[] BuildCardRowHeights(List<CombinationRecord> cards, int columns, float cardWidth)
        {
            var itemHeights = new float[cards.Count];
            for (int i = 0; i < cards.Count; i++) itemHeights[i] = CombinationCardHeight(cards[i], cardWidth);
            return PrototypeLayout.GridRowHeights(itemHeights, columns, CombinationCardGap);
        }

        float CombinationNameHeight(CombinationRecord combination, float cardWidth)
        {
            float innerWidth = Mathf.Max(1f, cardWidth - 10f);
            float nameWidth = Mathf.Max(1f, innerWidth - 48f);
            GUIStyle style = EditorStyles.wordWrappedLabel;
            float lineHeight = Mathf.Max(18f, style.lineHeight);
            string name = settings.DisplayName(combination);
            return PrototypeLayout.CombinationNameHeight(name, nameWidth, lineHeight,
                (text, width) => style.CalcHeight(new GUIContent(text), width));
        }

        internal static float CardNameTop(float thumbnailBottom) => thumbnailBottom + 3f;

        float CombinationCardHeight(CombinationRecord combination, float cardWidth)
        {
            float innerWidth = Mathf.Max(1f, cardWidth - 10f);
            float thumbnailHeight = PrototypeLayout.CombinationThumbnailHeight(innerWidth,
                (float)CombinationThumbnailCache.ThumbnailWidth / CombinationThumbnailCache.ThumbnailHeight);
            float nameY = CardNameTop(4f + thumbnailHeight);
            return nameY + CombinationNameHeight(combination, cardWidth) + 6f + 24f + 4f;
        }

        void DrawCard(CombinationRecord c, Rect rect, string listKey)
        {
            GUI.BeginGroup(rect);
            bool pending = c.decision == CombinationDecision.Pending;
            GUI.Box(new Rect(0f, 0f, rect.width, rect.height), GUIContent.none, EditorStyles.helpBox);
            float innerX = 5f;
            float innerWidth = Mathf.Max(1f, rect.width - 10f);
            float thumbnailHeight = PrototypeLayout.CombinationThumbnailHeight(innerWidth,
                (float)CombinationThumbnailCache.ThumbnailWidth / CombinationThumbnailCache.ThumbnailHeight);
            string thumbnailLabel;
            var thumbnail = thumbnails.Get(c.id, settings.AvatarRoot, settings, c, out thumbnailLabel);
            thumbnailLabel = CardThumbnailStatusLabel(thumbnailLabel);
            Rect thumbnailRect = new Rect(innerX, 4f, innerWidth, thumbnailHeight);
            string thumbnailTooltip = string.IsNullOrEmpty(thumbnailLabel)
                ? "Click to open or update the isolated Scene preview."
                : thumbnailLabel + ". Click to open or update the isolated Scene preview.";
            if (GUI.Button(thumbnailRect, new GUIContent(thumbnail,
                thumbnailTooltip), GUIStyle.none))
            { settings.SelectCombination(c.id); if (previewOpen) UpdateOpenPreview(c); else TogglePreview(c); Save("Open card preview"); }
            DrawCardStatusBadge(thumbnailRect, c);
            if (thumbnailLabel == "No preview" || thumbnailLabel == "Preview failed")
                DrawThumbnailPlaceholder(thumbnailRect, thumbnailLabel);
            string shownName = settings.DisplayName(c);
            string nameControl = CombinationNameControlName(listKey, c.id);
            combinationNameControlIds[nameControl] = c.id;
            visibleCombinationNameControls.Add(nameControl);
            float nameY = CardNameTop(thumbnailRect.yMax);
            const float iconSize = 22f;
            float nameWidth = Mathf.Max(1f, innerWidth - iconSize * 2f - 4f);
            float nameHeight = CombinationNameHeight(c, rect.width);
            Rect nameRect = new Rect(innerX, nameY, nameWidth, nameHeight);
            string nextName = CombinationNameField.Draw(nameRect, nameControl, shownName,
                out _, out _);
            bool editingName = GUI.GetNameOfFocusedControl() == nameControl;
            if (editingName) lastFocusedCombinationName = nameControl;
            else if (lastFocusedCombinationName == nameControl) lastFocusedCombinationName = null;
            if (nextName != shownName)
            {
                Undo.RecordObject(settings, "Rename combination"); c.nameOverride = nextName; Save("Rename combination");
                if (previewOpen && settings.selectedCombinationId == c.id) UpdateOpenPreview(c);
            }
            bool hasNameOverride = !string.IsNullOrWhiteSpace(c.nameOverride);
            bool showReset = CardNameResetVisible(hasNameOverride, editingName);
            Rect resetRect = new Rect(nameRect.xMax + 2f, nameY, iconSize, 22f);
            Rect infoRect = new Rect(resetRect.xMax + 2f, nameY, iconSize, 22f);
            GUIStyle resetStyle = showReset ? EditorStyles.miniButton : GUIStyle.none;
            GUIContent resetContent = showReset
                ? new GUIContent("\u21BA", "Reset name to generated name")
                : GUIContent.none;
            using (new EditorGUI.DisabledScope(!hasNameOverride))
                if (GUI.Button(resetRect, resetContent, resetStyle) && showReset && hasNameOverride)
                { Undo.RecordObject(settings, "Reset combination name"); AvatarPresetSettings.ResetNameToAutomatic(c); Save("Reset combination name"); }
            if (GUI.Button(infoRect, new GUIContent("i", "Show composition and recommendation details"), EditorStyles.miniButton))
            { infoPopupAnchor = GUIUtility.GUIToScreenRect(infoRect); requestedInfoPopup = c; }
            float buttonY = rect.height - 25f;
            float buttonWidth = Mathf.Max(1f, (innerWidth - 6f) / 2f);
            DrawDecisionButton(new Rect(innerX, buttonY, buttonWidth, 24f), "Enable", true, c);
            DrawDecisionButton(new Rect(innerX + buttonWidth + 6f, buttonY, buttonWidth, 24f), "Disable", false, c);
            GUI.EndGroup();
        }

        void DrawCardStatusBadge(Rect thumbnailRect, CombinationRecord combination)
        {
            bool pending = combination.decision == CombinationDecision.Pending;
            Color previousColor = GUI.color;
            GUI.color = pending ? new Color(.95f, .58f, .2f) :
                combination.decision == CombinationDecision.Enabled ? new Color(.35f, .8f, .45f) :
                new Color(.9f, .4f, .38f);
            string status = DecisionStatusText(combination.decision);
            float width = Mathf.Min(thumbnailRect.width - 8f,
                Mathf.Max(54f, EditorStyles.miniLabel.CalcSize(new GUIContent(status)).x + (pending ? 21f : 10f)));
            Rect badgeRect = new Rect(thumbnailRect.x + 4f, thumbnailRect.y + 4f, Mathf.Max(1f, width), 18f);
            GUI.Box(badgeRect, GUIContent.none, EditorStyles.helpBox);
            Rect labelRect = badgeRect;
            if (pending)
            {
                DrawPendingClock(new Rect(badgeRect.x + 3f, badgeRect.y + 3f, 12f, 12f), GUI.color);
                labelRect.x += 18f;
                labelRect.width -= 19f;
            }
            else
            {
                labelRect.x += 4f;
                labelRect.width -= 8f;
            }
            GUI.Label(labelRect, new GUIContent(status, DecisionTooltip(combination)), EditorStyles.miniLabel);
            GUI.color = previousColor;
        }

        static void DrawThumbnailPlaceholder(Rect thumbnailRect, string status)
        {
            Color previousColor = GUI.color;
            GUI.color = status == "Preview failed" ? new Color(.95f, .55f, .48f) : new Color(.75f, .78f, .82f);
            var iconStyle = new GUIStyle(EditorStyles.centeredGreyMiniLabel)
            {
                fontSize = 20,
                alignment = TextAnchor.MiddleCenter
            };
            GUI.Label(new Rect(thumbnailRect.x, thumbnailRect.center.y - 16f, thumbnailRect.width, 24f),
                status == "Preview failed" ? "!" : "\u25a7", iconStyle);
            GUI.Label(new Rect(thumbnailRect.x + 4f, thumbnailRect.yMax - 20f,
                Mathf.Max(1f, thumbnailRect.width - 8f), 16f), status, EditorStyles.centeredGreyMiniLabel);
            GUI.color = previousColor;
        }

        internal static string CardThumbnailStatusLabel(string status)
        {
            if (string.Equals(status, "No source avatar", StringComparison.Ordinal) ||
                string.Equals(status, "No preview", StringComparison.Ordinal)) return "No preview";
            if (string.Equals(status, "Preview unavailable", StringComparison.Ordinal) ||
                string.Equals(status, "Preview failed", StringComparison.Ordinal)) return "Preview failed";
            return status ?? string.Empty;
        }

        internal static string CombinationNameControlName(string listKey, string combinationId) =>
            "CombinationName_" + listKey + "_" + combinationId;

        void DrawHiddenCombinationNameField()
        {
            if (string.IsNullOrEmpty(lastFocusedCombinationName) || visibleCombinationNameControls.Contains(lastFocusedCombinationName)) return;
            if (!combinationNameControlIds.TryGetValue(lastFocusedCombinationName, out string id)) return;
            var combination = settings.FindCombination(id);
            if (combination == null) { lastFocusedCombinationName = null; return; }
            GUI.SetNextControlName(lastFocusedCombinationName);
            string current = settings.DisplayName(combination);
            string next = EditorGUI.DelayedTextField(new Rect(-10000, -10000, 1, 18), current);
            if (next != current)
            {
                Undo.RecordObject(settings, "Rename combination");
                combination.nameOverride = next;
                Save("Rename combination");
                if (previewOpen && settings.selectedCombinationId == combination.id) UpdateOpenPreview(combination);
            }
            if (GUI.GetNameOfFocusedControl() != lastFocusedCombinationName) lastFocusedCombinationName = null;
        }

        internal static string DecisionStatusText(CombinationDecision decision) => decision == CombinationDecision.Pending ? "Pending" : decision == CombinationDecision.Enabled ? "\u2713 Enabled" : "\u2715 Disabled";
        static string DecisionTooltip(CombinationRecord c) => c.decision == CombinationDecision.Pending
            ? "Pending; " + (c.recommendedEnabled ? "Enable is recommended." : "Disable is recommended.")
            : "Actual confirmed decision: " + c.decision + ".";
        static void DrawPendingClock(Rect rect, Color color)
        {
            float edge = 1.5f;
            EditorGUI.DrawRect(new Rect(rect.x + 4f, rect.y, rect.width - 8f, edge), color);
            EditorGUI.DrawRect(new Rect(rect.x + 4f, rect.yMax - edge, rect.width - 8f, edge), color);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y + 4f, edge, rect.height - 8f), color);
            EditorGUI.DrawRect(new Rect(rect.xMax - edge, rect.y + 4f, edge, rect.height - 8f), color);
            EditorGUI.DrawRect(new Rect(rect.x + 1.5f, rect.y + 2f, edge, 2.5f), color);
            EditorGUI.DrawRect(new Rect(rect.xMax - 3f, rect.y + 2f, edge, 2.5f), color);
            EditorGUI.DrawRect(new Rect(rect.x + 1.5f, rect.yMax - 4.5f, edge, 2.5f), color);
            EditorGUI.DrawRect(new Rect(rect.xMax - 3f, rect.yMax - 4.5f, edge, 2.5f), color);
            EditorGUI.DrawRect(new Rect(rect.center.x - .75f, rect.y + 3f, 1.5f, 4.5f), color);
            EditorGUI.DrawRect(new Rect(rect.center.x, rect.center.y - .75f, 3.5f, 1.5f), color);
        }
        void DrawDecisionButton(Rect rect, string label, bool enabled, CombinationRecord c)
        {
            bool pending = c.decision == CombinationDecision.Pending;
            bool marked = pending ? c.recommendedEnabled == enabled : (c.decision == CombinationDecision.Enabled) == enabled;
            string tooltip = DecisionButtonTooltip(c.decision, c.recommendedEnabled, enabled, label);
            var content = new GUIContent(DecisionButtonText(c.decision, c.recommendedEnabled, enabled, label), tooltip);
            Color previous = GUI.backgroundColor;
            if (marked && !pending) GUI.backgroundColor = enabled ? new Color(.55f, .95f, .62f) : new Color(1f, .62f, .6f);
            bool clicked = GUI.Button(new Rect(rect.x + 1, rect.y + 1, rect.width - 2, rect.height - 2), content, EditorStyles.miniButton);
            GUI.backgroundColor = previous;
            if (marked && pending)
            {
                Color outline = enabled ? new Color(.25f, .75f, .35f) : new Color(.85f, .35f, .3f);
                EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, 2), outline);
                EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - 2, rect.width, 2), outline);
                EditorGUI.DrawRect(new Rect(rect.x, rect.y, 2, rect.height), outline);
                EditorGUI.DrawRect(new Rect(rect.xMax - 2, rect.y, 2, rect.height), outline);
            }
            if (clicked) Confirm(c, enabled);
        }
        internal static string DecisionButtonMark(CombinationDecision decision, bool recommendedEnabled, bool buttonEnabled)
        {
            string recommendation = decision == CombinationDecision.Pending && recommendedEnabled == buttonEnabled
                ? "\u2606" : "";
            return recommendation + (buttonEnabled ? "\u2713 " : "\u2715 ");
        }
        internal static string DecisionButtonText(CombinationDecision decision, bool recommendedEnabled,
            bool buttonEnabled, string label)
        {
            return DecisionButtonMark(decision, recommendedEnabled, buttonEnabled) + label;
        }
        internal static string DecisionButtonTooltip(CombinationDecision decision, bool recommendedEnabled,
            bool buttonEnabled, string label)
        {
            if (decision != CombinationDecision.Pending) return "Set the actual decision to " + label + ".";
            bool recommended = recommendedEnabled == buttonEnabled;
            return (recommended ? "Recommended: " : "Not recommended: ") + label + ". Click to " +
                (recommended ? "confirm the recommendation." : "override the recommendation and confirm.");
        }
        void Confirm(CombinationRecord c, bool value) { c.decision = value ? CombinationDecision.Enabled : CombinationDecision.Disabled; c.lastConfirmedEnabled = value; Save("Confirm combination"); }
        void PendingMenu(List<CombinationRecord> filtered, List<CombinationRecord> pending)
        {
            bool all = CombinationFilterEngine.IsUnfiltered(settings, filtered); string scope = all ? "all" : "all filtered";
            var m = new GenericMenu();
            m.AddItem(new GUIContent("Confirm " + (all ? "all recommendations" : "all filtered recommendations") + " (" + pending.Count + ")"), false, () => OpenPendingConfirmation(pending, PendingAction.Recommendations));
            m.AddItem(new GUIContent("Enable " + scope + " pending (" + pending.Count + ") (override recommendations)"), false, () => OpenPendingConfirmation(pending, PendingAction.EnableAll));
            m.AddItem(new GUIContent("Disable " + scope + " pending (" + pending.Count + ") (override recommendations)"), false, () => OpenPendingConfirmation(pending, PendingAction.DisableAll)); m.ShowAsContext();
        }
        void OpenPendingConfirmation(List<CombinationRecord> rows, PendingAction action)
        {
            var dialog = CreateInstance<PendingConfirmationWindow>(); dialog.Initialize(settings, rows.Select(x => x.id).ToList(), action, this); dialog.ShowModalUtility();
        }
        internal void ApplyPendingSnapshot(List<string> ids, PendingAction action)
        {
            var result = DemoPipeline.ConfirmPendingSnapshot(settings, ids, action);
            Save("Bulk confirm pending"); ShowNotification(new GUIContent(result.Applied + " confirmed (" + result.enabled + " Enabled, " + result.disabled + " Disabled)" + (result.skipped > 0 ? "; " + result.skipped + " skipped" : "")));
        }
        void EnabledMenu()
        {
            var m = new GenericMenu(); m.AddItem(new GUIContent("Filtered / Enable"), false, () => SetEnabled(true, true)); m.AddItem(new GUIContent("Filtered / Disable"), false, () => SetEnabled(false, true));
            m.AddItem(new GUIContent("All / Enable"), false, () => SetEnabled(true, false)); m.AddItem(new GUIContent("All / Disable"), false, () => SetEnabled(false, false)); m.ShowAsContext();
        }
        void SetEnabled(bool value, bool filtered) { var rows = (filtered ? Visible() : settings.combinations.Where(x => x.wasPresent).ToList()).Where(x => x.decision != CombinationDecision.Pending); foreach (var c in rows) { c.decision = value ? CombinationDecision.Enabled : CombinationDecision.Disabled; c.lastConfirmedEnabled = c.recommendedEnabled = value; } Save("Bulk enabled state"); }
        void DrawPublish()
        {
            const float foot = 54;
            var eligible = settings.combinations.Where(c => c.wasPresent && c.decision == CombinationDecision.Enabled).ToList();
            int pending = settings.combinations.Count(c => c.wasPresent && c.decision == CombinationDecision.Pending);
            int selectedAvatars = settings.platforms.Where(p => p.selected && IsEligible(p.combinationId)).Select(p => p.combinationId).Distinct().Count();
            int selectedOperations = settings.platforms.Count(p => p.selected && IsEligible(p.combinationId));
            var runOperations = settings.platforms.Where(p => settings.runPlatformKeys.Contains(DemoPipeline.RunPlatformKey(p))).ToList();
            int completed = runOperations.Count(p => p.upload == OperationStatus.Uploaded || p.build == OperationStatus.BuildFailed || p.upload == OperationStatus.UploadFailed || p.upload == OperationStatus.Canceled);
            PrototypeLayout.DrawPublishFrame(foot,
                () =>
                {
                    GUILayout.Label("Build & Publish · SIMULATED", EditorStyles.boldLabel);
                    GUILayout.Label("Eligible avatars " + eligible.Count + "   Selected avatars " + selectedAvatars, EditorStyles.miniLabel);
                    GUILayout.Label("Platform operations " + selectedOperations + " selected   Run " + completed + "/" + runOperations.Count + "   Pending excluded " + pending, EditorStyles.miniLabel);
                    if (settings.sharedFailurePaused) GUILayout.Label("PAUSED · shared demo failure · Resume in footer", EditorStyles.boldLabel);
                },
                () => DrawPublishTable(eligible),
                () =>
                {
                    GUILayout.BeginHorizontal();
                    if (GUILayout.Button("Targets ▾", EditorStyles.toolbarButton, GUILayout.Width(78))) SelectionMenu();
                    if (GUILayout.Button("Reset", EditorStyles.toolbarButton, GUILayout.Width(58))) ResetSelections();
                    if (GUILayout.Button("Failure ▾", EditorStyles.toolbarButton, GUILayout.Width(78))) FailureMenu();
                    if (GUILayout.Button("Obsolete", EditorStyles.toolbarButton, GUILayout.Width(82))) { settings.showObsolete = !settings.showObsolete; Save("Toggle obsolete uploads"); }
                    if (GUILayout.Button(followActiveRows ? "Following" : "Follow rows", EditorStyles.toolbarButton, GUILayout.Width(92))) followActiveRows = true;
                    GUILayout.FlexibleSpace();
                    if (settings.sharedFailurePaused && GUILayout.Button("Resume demo", GUILayout.Width(112))) { DemoPipeline.ResumeAfterSharedFailure(settings); Save("Resume shared demo run"); }
                    if (DemoPipeline.HasWork(settings)) { if (GUILayout.Button("Cancel", GUILayout.Width(78))) { DemoPipeline.Cancel(settings); Save("Cancel simulation"); } }
                    else using (new EditorGUI.DisabledScope(selectedOperations == 0))
                        if (GUILayout.Button("Run demo", GUILayout.Width(Mathf.Min(150, position.width * .24f)))) StartSimulation();
                    GUILayout.EndHorizontal();
                });
            if (settings.showObsolete) DrawObsolete();
        }
        void DrawPublishTable(List<CombinationRecord> eligible)
        {
            bool errors = !string.IsNullOrEmpty(settings.errorCombinationId);
            float listWidth = PrototypeLayout.PublishListWidth(position.width, errors);
            EditorGUILayout.BeginHorizontal(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            EditorGUILayout.BeginVertical(GUILayout.Width(listWidth), GUILayout.ExpandHeight(true));
            DrawTable(eligible, listWidth);
            EditorGUILayout.EndVertical();
            if (errors)
            {
                EditorGUILayout.BeginVertical(GUILayout.Width(position.width - listWidth), GUILayout.ExpandHeight(true));
                DrawError();
                EditorGUILayout.EndVertical();
            }
            EditorGUILayout.EndHorizontal();
        }
        void DrawTable(List<CombinationRecord> eligible, float width)
        {
            Rect tableRect = Rect.zero;
            PrototypeLayout.DrawPublishViewport(viewport => tableRect = viewport);
            float height = tableRect.height; float totalHeight = eligible.Count * 42;
            var pointer = Event.current.mousePosition - tableRect.position;
            bool pointerInsideList = pointer.x >= 0 && pointer.x < width && pointer.y >= 0 && pointer.y < height;
            if (pointerInsideList && Event.current.type == EventType.ScrollWheel) followActiveRows = false;
            if (pointerInsideList && pointer.x >= width - 18 && (Event.current.type == EventType.MouseDown || Event.current.type == EventType.MouseDrag)) followActiveRows = false;
            if (followActiveRows)
            {
                int active = eligible.FindIndex(c => settings.platforms.Any(p => p.combinationId == c.id && (p.build == OperationStatus.Queued || p.build == OperationStatus.Building || p.upload == OperationStatus.Queued || p.upload == OperationStatus.Uploading || p.upload == OperationStatus.Verifying)));
                if (active >= 0)
                {
                    float rowTop = active * 42;
                    if (rowTop < tableScrollY || rowTop + 42 > tableScrollY + height - 34) tableScrollY = Mathf.Clamp(rowTop - Mathf.Max(0, height - 76), 0, Mathf.Max(0, totalHeight - (height - 34)));
                }
            }
            float contentWidth = Mathf.Max(0f, width - 16f); GUI.Box(new Rect(tableRect.x, tableRect.y, contentWidth, 34), GUIContent.none, EditorStyles.toolbar);
            GUI.Label(new Rect(tableRect.x + 8, tableRect.y, contentWidth * .29f, 22), "Avatar / execution", EditorStyles.boldLabel);
            var eligibleStates = settings.platforms.Where(s => IsEligible(s.combinationId)).ToList();
            bool allSelected = eligibleStates.Count > 0 && eligibleStates.All(s => s.selected);
            bool anySelected = eligibleStates.Any(s => s.selected);
            EditorGUI.showMixedValue = anySelected && !allSelected;
            bool nextAll = GUI.Toggle(new Rect(tableRect.x + contentWidth * .30f, tableRect.y + 5, 54, 20), allSelected, "All");
            EditorGUI.showMixedValue = false;
            if (nextAll != allSelected) SetAll(nextAll, true);
            float columnStart = contentWidth * .45f;
            float columnStep = contentWidth * .1833333f;
            for (int p = 0; p < Platforms.Length; p++)
            {
                float x = tableRect.x + columnStart + p * columnStep; GUI.Label(new Rect(x, tableRect.y, columnStep, 18), PlatformName(Platforms[p]), EditorStyles.boldLabel);
                var col = settings.platforms.Where(s => s.platform == Platforms[p] && IsEligible(s.combinationId)).ToList();
                bool all = col.Count > 0 && col.All(s => s.selected); bool any = col.Any(s => s.selected);
                EditorGUI.showMixedValue = any && !all;
                bool next = GUI.Toggle(new Rect(x, tableRect.y + 17, columnStep, 16), all, "Column");
                EditorGUI.showMixedValue = false;
                if (next != all) SetColumn(Platforms[p], next);
            }
            Rect rowViewport = PrototypeLayout.PublishRows(width, height);
            rowViewport.position += tableRect.position;
            var scroll = GUI.BeginScrollView(rowViewport, new Vector2(0, tableScrollY), new Rect(0, 0, contentWidth, totalHeight)); tableScrollY = scroll.y;
            Vector2Int visibleRows = PrototypeLayout.VisiblePublishRows(tableScrollY, position.height, eligible.Count);
            for (int i = visibleRows.x; i < visibleRows.y; i++) DrawRow(eligible[i], i, contentWidth);
            GUI.EndScrollView();
        }
        void DrawRow(CombinationRecord c, int i, float width)
        {
            float y = i * 42; if (i % 2 == 0) EditorGUI.DrawRect(new Rect(0, y, width, 42), new Color(.2f, .2f, .2f, .25f));
            GUI.Label(new Rect(8, y + 2, width * .29f, 18), settings.DisplayName(c)); GUI.Label(new Rect(8, y + 21, width * .29f, 17), "ID " + c.id.Substring(0, Math.Min(c.id.Length, 12)) + " · BP " + c.blueprintId, EditorStyles.miniLabel);
            bool row = Platforms.All(p => settings.FindPlatform(c.id, p).selected); bool anyRow = Platforms.Any(p => settings.FindPlatform(c.id, p).selected);
            EditorGUI.showMixedValue = anyRow && !row;
            bool nrow = GUI.Toggle(new Rect(width * .30f, y + 8, 54, 22), row, "Row");
            EditorGUI.showMixedValue = false;
            if (row != nrow) SetRow(c, nrow);
            for (int p = 0; p < Platforms.Length; p++)
            {
                float step = width * .1833333f, x = width * .45f + p * step; var state = settings.FindPlatform(c.id, Platforms[p]); bool latest = DemoPipeline.Freshness(state) == DemoFreshness.Latest;
                bool next = GUI.Toggle(new Rect(x, y + 1, step, 19), state.selected, "Select"); if (next != state.selected) SelectOne(state, next, latest);
                string status = OperationLabel(state) + " / " + DemoPipeline.Freshness(state) + " · DEMO";
                if (GUI.Button(new Rect(x, y + 21, Mathf.Max(56, step - 3), 17), status, EditorStyles.miniButton) && (state.build == OperationStatus.BuildFailed || state.upload == OperationStatus.UploadFailed)) { settings.errorCombinationId = c.id; settings.errorPlatform = Platforms[p]; }
                if (state.build == OperationStatus.Building || state.upload == OperationStatus.Uploading) EditorGUI.ProgressBar(new Rect(x + step - 21, y + 4, 19, 12), state.progress, "");
            }
        }
        static string OperationLabel(PlatformRecord state)
        {
            if (state.upload == OperationStatus.Verifying) return "Verifying";
            if (state.upload == OperationStatus.UploadFailed) return "Upload failed";
            if (state.build == OperationStatus.BuildFailed) return "Build failed";
            if (state.upload == OperationStatus.Uploaded) return "Uploaded";
            if (state.upload == OperationStatus.Uploading) return "Uploading";
            if (state.build == OperationStatus.Building) return "Building";
            if (state.build == OperationStatus.Canceled || state.upload == OperationStatus.Canceled) return "Canceled";
            if (state.build == OperationStatus.Queued || state.upload == OperationStatus.Queued) return "Queued";
            if (state.build == OperationStatus.Built) return "Built";
            return "Not started";
        }
        void SelectOne(PlatformRecord s, bool value, bool latest)
        {
            if (!value) { s.selected = false; Save("Deselect platform"); return; }
            if (latest) { int choice = EditorUtility.DisplayDialogComplex("Latest target warning · DEMO (1)", "This target is marked Latest in demo state. This prototype cannot verify a remote version.", "Select all", "Cancel", "Select non-latest only"); if (choice != 0) return; }
            s.selected = true; s.selectionOverridden = true; Save("Select platform");
        }
        void SetRow(CombinationRecord c, bool value)
        {
            var states = Platforms.Select(p => settings.FindPlatform(c.id, p)).ToList(); int choice = value ? WarnForLatest(states) : 0;
            if (choice == 1) return;
            DemoPipeline.SetSelections(states, value, choice == 2); Save("Select row");
        }
        void SetColumn(UploadPlatform platform, bool value)
        {
            var rows = settings.platforms.Where(s => s.platform == platform && IsEligible(s.combinationId)).ToList();
            int choice = value ? WarnForLatest(rows) : 0;
            if (choice == 1) return;
            DemoPipeline.SetSelections(rows, value, choice == 2); Save("Select column");
        }
        void SelectionMenu()
        {
            var m = new GenericMenu(); m.AddItem(new GUIContent("Whole table / Select all"), false, () => SetAll(true, true)); m.AddItem(new GUIContent("Whole table / Non-latest only"), false, SelectNonLatest); m.AddItem(new GUIContent("Whole table / Clear"), false, () => SetAll(false, false)); m.ShowAsContext();
        }
        void SelectNonLatest()
        {
            var states = settings.platforms.Where(s => IsEligible(s.combinationId));
            DemoPipeline.SetSelections(states, true, true); Save("Select non-latest targets");
        }
        void SetAll(bool value, bool warn)
        {
            var rows = settings.platforms.Where(s => IsEligible(s.combinationId)).ToList(); int choice = value && warn ? WarnForLatest(rows) : 0;
            if (choice == 1) return;
            DemoPipeline.SetSelections(rows, value, choice == 2); Save("Select table targets");
        }
        int WarnForLatest(IEnumerable<PlatformRecord> states)
        {
            int count = DemoPipeline.CountNewLatestSelections(states);
            if (count == 0) return 0;
            return EditorUtility.DisplayDialogComplex("Latest targets warning · DEMO (" + count + ")", count + " newly selected target(s) are marked Latest in demo state. This is not a remote version check.", "Select all", "Cancel", "Non-latest only");
        }
        void ResetSelections() { foreach (var s in settings.platforms) { s.selected = DemoPipeline.Freshness(s) != DemoFreshness.Latest || s.build == OperationStatus.BuildFailed || s.upload == OperationStatus.UploadFailed; s.selectionOverridden = false; } Save("Reset recommendations"); }
        void FailureMenu()
        {
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("Inject next build failure"), false, () => { settings.failNextBuild = true; settings.failNextUpload = settings.failNextSharedFailure = false; Save("Arm demo build failure"); });
            menu.AddItem(new GUIContent("Inject next upload failure"), false, () => { settings.failNextUpload = true; settings.failNextBuild = settings.failNextSharedFailure = false; Save("Arm demo upload failure"); });
            menu.AddItem(new GUIContent("Inject next shared pipeline pause"), false, () => { settings.failNextSharedFailure = true; settings.failNextBuild = settings.failNextUpload = false; Save("Arm shared demo failure"); });
            menu.AddItem(new GUIContent("Clear failure injection"), false, () => { settings.failNextBuild = settings.failNextUpload = settings.failNextSharedFailure = false; Save("Clear demo failure injection"); });
            menu.ShowAsContext();
        }
        void StartSimulation(bool retryOnly = false)
        {
            if (DemoPipeline.HasWork(settings)) return;
            settings.runPlatformKeys.Clear();
            var ids = settings.platforms.Where(s => s.selected && IsEligible(s.combinationId)).Select(s => s.combinationId).Distinct().ToList();
            foreach (var id in ids)
            {
                var c = settings.FindCombination(id); if (c == null) continue;
                DemoPipeline.Queue(settings, c, !retryOnly, retryOnly);
            }
            foreach (var state in settings.platforms.Where(s => s.selected && IsEligible(s.combinationId) && s.upload != OperationStatus.Uploaded && !string.IsNullOrEmpty(s.attemptId)))
                if (!settings.runPlatformKeys.Contains(DemoPipeline.RunPlatformKey(state))) settings.runPlatformKeys.Add(DemoPipeline.RunPlatformKey(state));
            var unfinished = settings.platforms.Where(s => s.selected && IsEligible(s.combinationId) && s.upload != OperationStatus.Uploaded).ToList();
            if (settings.failNextBuild)
            {
                var target = unfinished.FirstOrDefault(s => s.build == OperationStatus.Queued);
                if (target != null) target.injectBuildFailure = true;
                settings.failNextBuild = false;
            }
            else if (!retryOnly && settings.failNextUpload)
            {
                var target = unfinished.FirstOrDefault(s => s.build == OperationStatus.Built && s.upload == OperationStatus.Queued) ?? unfinished.FirstOrDefault(s => s.build == OperationStatus.Queued);
                if (target != null) target.injectUploadFailure = true;
                settings.failNextUpload = false;
            }
            if (!retryOnly && settings.failNextSharedFailure && DemoPipeline.HasWork(settings))
            {
                DemoPipeline.PauseForSharedFailure(settings);
                settings.failNextSharedFailure = false;
            }
            Save("Run simulated pipeline");
        }
        void DrawError()
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            errorDetailScroll = EditorGUILayout.BeginScrollView(errorDetailScroll, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            GUILayout.Label("Error details · DEMO", EditorStyles.boldLabel); var s = settings.FindPlatform(settings.errorCombinationId, settings.errorPlatform);
            if (s != null)
            {
                GUILayout.Label(settings.DisplayName(settings.FindCombination(s.combinationId)) + " / " + PlatformName(s.platform)); GUILayout.Label("Failed stage: " + (s.build == OperationStatus.BuildFailed ? "Build" : "Upload"));
                errorScroll = EditorGUILayout.BeginScrollView(errorScroll, GUILayout.Height(75)); GUILayout.Label(s.error, EditorStyles.wordWrappedLabel); EditorGUILayout.EndScrollView();
                var related = AvatarPresetSettings.Resolve(s.errorTargetId);
                GUILayout.Label("Related target: " + (related ? related.name : "not identifiable in demo"), EditorStyles.miniLabel);
                using (new EditorGUI.DisabledScope(!related))
                    if (GUILayout.Button("Select related source object")) Selection.activeGameObject = related;
                bool rawLogWasShown = showRawLog;
                showRawLog = EditorGUILayout.Foldout(rawLogWasShown, "Raw log", true);
                if (rawLogWasShown) { errorScroll = EditorGUILayout.BeginScrollView(errorScroll, GUILayout.Height(70)); GUILayout.TextArea(s.rawLog); EditorGUILayout.EndScrollView(); }
                if (GUILayout.Button("Copy raw log")) EditorGUIUtility.systemCopyBuffer = s.rawLog; if (GUILayout.Button("Show raw log")) EditorUtility.DisplayDialog("Raw demo log", s.rawLog, "Close");
                GUILayout.Label("Retry keeps confirmed successful upload stages and requeues only unfinished work.", EditorStyles.wordWrappedMiniLabel);
                using (new EditorGUI.DisabledScope(DemoPipeline.HasWork(settings)))
                    if (GUILayout.Button("Retry failed / unfinished")) StartSimulation(true);
            }
            if (GUILayout.Button("Previous error")) NavigateError(-1); if (GUILayout.Button("Next error")) NavigateError(1); if (GUILayout.Button("Close")) settings.errorCombinationId = "";
            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();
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
            var sceneView = SceneView.lastActiveSceneView ?? EditorWindow.GetWindow<SceneView>();
            if (sceneView == null)
            {
                EditorUtility.DisplayDialog("Scene view unavailable", "Unity could not open a Scene view for the isolated preview.", "OK");
                return;
            }
            sceneView.Focus();
            previousStage = StageUtility.GetCurrentStage();
            previewStage = CreateInstance<CombinationPreviewStage>();
            previewStage.hideFlags = HideFlags.HideAndDontSave;
            previewStage.Initialize(settings.AvatarRoot, settings, c.optionIds, settings.DisplayName(c));
            try
            {
                StageUtility.GoToStage(previewStage, false);
                if (StageUtility.GetCurrentStage() != previewStage)
                    throw new InvalidOperationException("Unity did not enter the isolated preview Stage.");
                previewStage.CreatePreviewContent();
            }
            catch (Exception exception)
            {
                if (previewStage != null && StageUtility.GetCurrentStage() == previewStage)
                {
                    try
                    {
                        if (previousStage != null && previousStage.stageHandle.IsValid()) StageUtility.GoToStage(previousStage, true);
                        else StageUtility.GoToMainStage();
                    }
                    catch (Exception restoreException)
                    {
                        Debug.LogWarning("Could not restore the prior Unity stage after preview opening failed. " + restoreException.Message);
                        StageUtility.GoToMainStage();
                    }
                }
                if (previewStage != null) DestroyImmediate(previewStage);
                previewStage = null;
                EditorUtility.DisplayDialog("Preview could not open", "Unity could not enter the isolated Scene preview. " + exception.Message, "OK");
                return;
            }
            previewOpen = true;
        }
        void UpdateOpenPreview(CombinationRecord c)
        {
            if (previewOpen && previewStage != null && StageUtility.GetCurrentStage() == previewStage)
                previewStage.UpdateSelection(c.optionIds, settings.DisplayName(c));
        }
        void ReleasePreviewAfterExternalNavigation()
        {
            previewOpen = false; previewStage = null; previousStage = null;
        }
        void ClosePreview()
        {
            if (!previewOpen) return;
            var closingStage = previewStage;
            if (closingStage != null && StageUtility.GetCurrentStage() == closingStage)
            {
                try { if (previousStage != null && previousStage.stageHandle.IsValid()) StageUtility.GoToStage(previousStage, true); else StageUtility.GoToMainStage(); }
                catch (Exception exception)
                {
                    Debug.LogWarning("Could not restore the prior Unity stage; returning to the main stage. " + exception.Message);
                    StageUtility.GoToMainStage();
                }
            }
            previewOpen = false; previewStage = null; previousStage = null;
            if (closingStage != null) DestroyImmediate(closingStage);
        }
        static string PlatformName(UploadPlatform platform) { return platform == UploadPlatform.IOS ? "iOS" : platform.ToString(); }
    }

    sealed class CombinationInfoPopup : PopupWindowContent
    {
        const float PopupWidth = 320f;
        const float MinimumPopupHeight = 170f;
        const float MaximumPopupHeight = 440f;
        readonly AvatarPresetSettings settings;
        readonly string combinationId;
        readonly AvatarPresetUploaderWindow owner;
        Vector2 scroll;

        internal CombinationInfoPopup(AvatarPresetSettings settings, string combinationId, AvatarPresetUploaderWindow owner)
        { this.settings = settings; this.combinationId = combinationId; this.owner = owner; }

        public override Vector2 GetWindowSize()
        {
            var combination = settings ? settings.FindCombination(combinationId) : null;
            if (combination == null) return new Vector2(PopupWidth, MinimumPopupHeight);

            float textWidth = PopupWidth - 44f;
            float headingHeight = 30f + EditorStyles.boldLabel.CalcHeight(new GUIContent("Composition"), textWidth);
            headingHeight += 6f + EditorStyles.boldLabel.CalcHeight(new GUIContent(
                combination.decision == CombinationDecision.Pending ? "Recommendation" : "Decision"), textWidth);
            float wrappedContentHeight = EditorStyles.wordWrappedLabel.CalcHeight(
                new GUIContent(settings.FeatureComposition(combination)), textWidth);
            float controlHeight = 0f;
            if (combination.decision == CombinationDecision.Pending)
            {
                string reason = combination.confirmedBefore
                    ? "Reappeared combination; recommends its previous confirmed decision."
                    : "New combination; recommends Enabled by default.";
                wrappedContentHeight += EditorStyles.wordWrappedMiniLabel.CalcHeight(new GUIContent(reason), textWidth);
                controlHeight = EditorGUIUtility.singleLineHeight;
            }
            else
            {
                wrappedContentHeight += EditorStyles.wordWrappedMiniLabel.CalcHeight(
                    new GUIContent("Confirmed " + combination.decision + "."), textWidth);
            }
            return new Vector2(PopupWidth,
                PrototypeLayout.CombinationInfoPopupHeight(headingHeight, wrappedContentHeight, controlHeight,
                    36f, MinimumPopupHeight, MaximumPopupHeight));
        }

        public override void OnGUI(Rect rect)
        {
            var combination = settings ? settings.FindCombination(combinationId) : null;
            if (combination == null) { GUILayout.Label("Combination is no longer available.", EditorStyles.wordWrappedLabel); return; }
            scroll = EditorGUILayout.BeginScrollView(scroll, false, false,
                GUILayout.Width(rect.width), GUILayout.Height(rect.height));
            GUILayout.Label("Composition", EditorStyles.boldLabel);
            GUILayout.Label(settings.FeatureComposition(combination), EditorStyles.wordWrappedLabel);
            GUILayout.Space(6);
            GUILayout.Label(combination.decision == CombinationDecision.Pending ? "Recommendation" : "Decision", EditorStyles.boldLabel);
            if (combination.decision == CombinationDecision.Pending)
            {
                string reason = combination.confirmedBefore
                    ? "Reappeared combination; recommends its previous confirmed decision."
                    : "New combination; recommends Enabled by default.";
                GUILayout.Label(reason, EditorStyles.wordWrappedMiniLabel);
                bool next = EditorGUILayout.ToggleLeft("Recommend Enabled", combination.recommendedEnabled);
                if (next != combination.recommendedEnabled)
                {
                    Undo.RecordObject(settings, "Change pending recommendation");
                    AvatarPresetSettings.SetPendingRecommendation(combination, next);
                    EditorUtility.SetDirty(settings);
                    owner.SavePopupEdit("Change pending recommendation");
                }
            }
            else GUILayout.Label("Confirmed " + combination.decision + ".", EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.EndScrollView();
        }
    }

    public sealed class PendingConfirmationWindow : EditorWindow
    {
        AvatarPresetSettings settings;
        AvatarPresetUploaderWindow owner;
        List<string> ids;
        PendingAction action;
        int enabled, disabled;
        public void Initialize(AvatarPresetSettings source, List<string> targets, PendingAction pendingAction, AvatarPresetUploaderWindow parent)
        {
            settings = source; ids = targets; action = pendingAction; owner = parent;
            foreach (var id in ids) { var row = settings.FindCombination(id); if (row == null) continue; bool value = action == PendingAction.Recommendations ? row.recommendedEnabled : action == PendingAction.EnableAll; if (value) enabled++; else disabled++; }
            string title = action == PendingAction.Recommendations ? "Confirm pending recommendations" : action == PendingAction.EnableAll ? "Enable all pending" : "Disable all pending";
            titleContent = new GUIContent(title); minSize = maxSize = new Vector2(360, action == PendingAction.Recommendations ? 205 : 230);
        }
        void OnGUI()
        {
            string operation = action == PendingAction.Recommendations ? "Confirm " + ids.Count + " pending combination(s)?" : action == PendingAction.EnableAll ? "Enable all " + ids.Count + " matching Pending combination(s)?" : "Disable all " + ids.Count + " matching Pending combination(s)?";
            EditorGUILayout.LabelField(operation, EditorStyles.boldLabel);
            EditorGUILayout.Space(6); EditorGUILayout.LabelField("Result", EditorStyles.boldLabel);
            EditorGUILayout.LabelField("Enabled: " + enabled + "    Disabled: " + disabled);
            EditorGUILayout.Space(5);
            string explanation = action == PendingAction.Recommendations
                ? "Only matching Pending combinations are affected. Already-confirmed decisions will not change."
                : action == PendingAction.EnableAll
                    ? "Every matching Pending row will become Enabled, regardless of recommendation. Already-confirmed decisions will not change."
                    : "Every matching Pending row will become Disabled, regardless of recommendation. Already-confirmed decisions will not change.";
            EditorGUILayout.HelpBox(explanation, MessageType.Info);
            GUILayout.FlexibleSpace(); EditorGUILayout.BeginHorizontal(); GUILayout.FlexibleSpace();
            if (GUILayout.Button("Cancel", GUILayout.Width(80))) Close();
            string confirm = action == PendingAction.Recommendations ? "Confirm " + ids.Count : action == PendingAction.EnableAll ? "Enable " + ids.Count : "Disable " + ids.Count;
            if (GUILayout.Button(confirm, GUILayout.Width(100))) { owner.ApplyPendingSnapshot(ids, action); Close(); }
            EditorGUILayout.EndHorizontal(); GUILayout.Space(4);
        }
    }

}
