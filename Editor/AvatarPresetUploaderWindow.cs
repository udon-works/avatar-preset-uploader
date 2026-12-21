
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
        Vector2 configureScroll, filterScroll, pendingCardsScroll, regularCardsScroll, errorScroll, errorDetailScroll, combinationDetailScroll;
        float tableScrollY;
        bool showRawLog, followActiveRows = true;
        readonly Dictionary<string, bool> showAllGroups = new Dictionary<string, bool>();
        readonly Dictionary<string, string> groupSearch = new Dictionary<string, string>();
        readonly HashSet<string> collapsedConfigureGroups = new HashSet<string>();
        readonly HashSet<string> collapsedConfigureOptions = new HashSet<string>();
        readonly List<Rect> drawnCardRects = new List<Rect>();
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
        void ScheduleSave() { if (saveRegistered) return; EditorApplication.delayCall += SaveDelayed; saveRegistered = true; }
        void SaveDelayed() { saveRegistered = false; if (settings) AssetDatabase.SaveAssets(); }
        void SaveNow() { if (saveRegistered) { EditorApplication.delayCall -= SaveDelayed; saveRegistered = false; } if (settings) AssetDatabase.SaveAssets(); }

        void OnGUI()
        {
            if (!settings) settings = LoadOrCreate();
            var oldTab = tab; GUILayout.Space(5);
            EditorGUILayout.HelpBox("Prototype — no actual uploads.", MessageType.Info);
            int pendingCount = settings.combinations.Count(x => x.wasPresent && x.decision == CombinationDecision.Pending);
            TabLabels[1] = "2. Combinations" + (pendingCount > 0 ? " (" + pendingCount + ")" : "");
            tab = GUILayout.Toolbar(tab, TabLabels, GUILayout.Height(26)); if (oldTab != tab && tab != 1) ClosePreview();
            if (tab == 0)
            {
                DrawConfigure();
                ConfigureNameField.FinishConfigureEvent();
            }
            else
            {
                Rect contentRect = PrototypeLayout.ReserveContentRect();
                EditorGUI.BeginChangeCheck();
                if (tab == 1) DrawCombinations(contentRect); else DrawPublish(contentRect);
                if (EditorGUI.EndChangeCheck()) { CombinationEngine.SyncObsoleteUploads(settings); EditorUtility.SetDirty(settings); ScheduleSave(); }
            }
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

        void DrawCombinations(Rect contentRect)
        {
            RefreshPendingPresentation();
            var selected = settings.FindCombination(settings.selectedCombinationId);
            int pendingCount = settings.combinations.Count(x => x.wasPresent && x.decision == CombinationDecision.Pending);
            var layout = PrototypeLayout.Combinations(contentRect.width, contentRect.height, settings.filtersExpanded, selected != null && selected.wasPresent, settings.pendingReviewExpanded, pendingCount);
            float detailHeight = layout.detailHeight;
            float bodyHeight = layout.bodyHeight;
            GUILayout.BeginArea(contentRect);
            float filterWidth = layout.filterWidth;
            GUI.BeginGroup(new Rect(0, 0, contentRect.width, bodyHeight));
            EditorGUILayout.BeginHorizontal(); DrawFilters(bodyHeight, filterWidth); DrawCards(bodyHeight, contentRect.width - filterWidth); EditorGUILayout.EndHorizontal();
            GUI.EndGroup();
            if (selected != null && selected.wasPresent)
            {
                var detailRect = new Rect(0, bodyHeight + 3, contentRect.width, detailHeight);
                GUILayout.BeginArea(detailRect); DrawDetail(selected); GUILayout.EndArea();
            }
            GUILayout.EndArea();
        }
        void DrawFilters(float availableHeight, float filterWidth)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox, GUILayout.Width(filterWidth), GUILayout.Height(availableHeight));
            settings.filtersExpanded = EditorGUILayout.Foldout(settings.filtersExpanded, settings.filtersExpanded ? "Filters" : "F", true, EditorStyles.boldLabel);
            if (settings.filtersExpanded)
            {
                filterScroll = EditorGUILayout.BeginScrollView(filterScroll, GUILayout.ExpandHeight(true));
                EditorGUILayout.BeginHorizontal(); settings.filterMode = (CombinationFilterMode)GUILayout.Toolbar((int)settings.filterMode, new[] { "Search by Name", "Filter by Options" });
                if (GUILayout.Button("Reset all", GUILayout.Width(58))) ResetFilters(); EditorGUILayout.EndHorizontal();
                using (new EditorGUI.DisabledScope(settings.filterMode != CombinationFilterMode.SearchByName)) settings.search = EditorGUILayout.TextField("Name", settings.search);
                using (new EditorGUI.DisabledScope(settings.filterMode != CombinationFilterMode.FilterByOptions))
                foreach (var g in settings.groups)
                {
                    if (g == null || g.options == null) continue;
                    int conditions = settings.optionFilters.Count(x => x != null && x.choice != FilterChoice.Ignore && g.options.Any(o => o != null && o.id == x.optionId));
                    EditorGUILayout.BeginVertical(EditorStyles.helpBox); EditorGUILayout.BeginHorizontal(); bool open = settings.expandedFilters.Contains(g.id); bool next = EditorGUILayout.Foldout(open, g.name + " · " + GroupModeLabel(g.mode) + " (" + conditions + " condition" + (conditions == 1 ? "" : "s") + ")", true);
                    if (next != open) { if (next) settings.expandedFilters.Add(g.id); else settings.expandedFilters.Remove(g.id); }
                    if (GUILayout.Button(new GUIContent("...", "Group filter actions"), EditorStyles.miniButton, GUILayout.Width(28))) GroupFilterMenu(g); EditorGUILayout.EndHorizontal();
                    if (!next) { EditorGUILayout.EndVertical(); continue; }
                    if (!showAllGroups.ContainsKey(g.id)) showAllGroups[g.id] = false;
                    bool expanded = showAllGroups[g.id]; int limit = expanded ? g.options.Count : Math.Min(5, g.options.Count);
                    if (expanded) { string query; groupSearch.TryGetValue(g.id, out query); groupSearch[g.id] = EditorGUILayout.TextField("Search options", query ?? ""); }
                    for (int i = 0; i < g.options.Count && (expanded || i < limit); i++)
                    {
                        var o = g.options[i]; if (o == null || expanded && !string.IsNullOrEmpty(groupSearch[g.id]) && o.name.IndexOf(groupSearch[g.id], StringComparison.OrdinalIgnoreCase) < 0) continue;
                        var state = GetOptionFilter(o.id);
                        string mark = state == FilterChoice.Include ? "✓" : state == FilterChoice.Exclude ? "⊖" : "—";
                        Color previousColor = GUI.color;
                        if (state == FilterChoice.Exclude) GUI.color = previousColor * new Color(.7f, .7f, .7f, 1f);
                        bool changed = GUILayout.Button(new GUIContent(mark + "   " + o.name, "Cycle Include → Exclude → Ignore"), EditorStyles.miniButton);
                        var optionRect = GUILayoutUtility.GetLastRect();
                        GUI.color = previousColor;
                        if (state == FilterChoice.Exclude)
                        {
                            var style = EditorStyles.miniButton;
                            float markWidth = style.CalcSize(new GUIContent(mark + "   ")).x;
                            float textWidth = style.CalcSize(new GUIContent(o.name)).x;
                            float x = Mathf.Min(optionRect.xMax - 2, optionRect.x + style.padding.left + markWidth);
                            float width = Mathf.Max(0, Mathf.Min(textWidth, optionRect.xMax - x - style.padding.right));
                            if (width > 0) EditorGUI.DrawRect(new Rect(x, optionRect.center.y, width, 1f), new Color(.55f, .55f, .55f, 1f));
                        }
                        if (changed) SetOptionFilter(o.id, state == FilterChoice.Ignore ? FilterChoice.Include : state == FilterChoice.Include ? FilterChoice.Exclude : FilterChoice.Ignore);
                    }
                    if (!expanded && g.options.Count > 5 && GUILayout.Button("Show all (" + g.options.Count + ")", EditorStyles.miniButton)) showAllGroups[g.id] = true;
                    EditorGUILayout.EndVertical();
                }
                using (new EditorGUI.DisabledScope(settings.filterMode != CombinationFilterMode.FilterByOptions))
                if (settings.groups.Any(g => g != null && g.mode == GroupMode.MultipleAllowed))
                {
                    settings.advancedMatchingExpanded = EditorGUILayout.Foldout(settings.advancedMatchingExpanded, "Advanced matching", true);
                    if (settings.advancedMatchingExpanded)
                        foreach (var group in settings.groups.Where(g => g != null && g.mode == GroupMode.MultipleAllowed))
                            SetGroupMatchAll(group.id, EditorGUILayout.ToggleLeft(group.name + " · " + GroupModeLabel(group.mode) + ": Match all included options", GetGroupMatchAll(group.id)));
                }
                DrawSharedFilters();
                settings.advancedFiltersExpanded = EditorGUILayout.Foldout(settings.advancedFiltersExpanded, "Advanced filters", true);
                if (settings.advancedFiltersExpanded) settings.uploadFilter = ChoiceToolbar("Freshness / execution", settings.uploadFilter, new[] { "Any", "Not latest", "Latest", "Failed" });
                EditorGUILayout.EndScrollView();
            }
            EditorGUILayout.EndVertical();
        }
        void DrawSharedFilters()
        {
            settings.decisionFilter = ChoiceToolbar("Decision", settings.decisionFilter, new[] { "Any decision", "Pending", "Enabled", "Disabled" });
            settings.pendingHistoryFilter = ChoiceToolbar("Pending history", settings.pendingHistoryFilter, new[] { "Any pending", "New pending", "Reappeared" });
        }
        static int ChoiceToolbar(string label, int value, string[] choices) { int selected = EditorGUILayout.Popup(label, Mathf.Clamp(value + 1, 0, choices.Length - 1), choices); return selected - 1; }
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
        void DrawCards(float availableHeight, float availableWidth)
        {
            var filtered = Visible(); var pending = CombinationFilterEngine.PendingReview(filtered); var regular = CombinationFilterEngine.Regular(filtered, settings.includePending);
            EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.Height(availableHeight)); EditorGUILayout.BeginHorizontal(); GUILayout.Label(filtered.Count + " matching combination(s)", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(pending.Count == 0)) if (GUILayout.Button("Pending actions...", GUILayout.Width(130))) PendingMenu(filtered, pending);
            if (GUILayout.Button("Bulk enabled...", GUILayout.Width(120))) EnabledMenu(); EditorGUILayout.EndHorizontal();
            GUILayout.Label(pending.Count + " decision(s) pending. Recommendations are not confirmed.", EditorStyles.miniLabel);
            if (pending.Count > 0)
            {
                settings.pendingReviewExpanded = EditorGUILayout.Foldout(settings.pendingReviewExpanded, "Pending Review (" + pending.Count + ")", true, EditorStyles.foldoutHeader);
            }
            settings.includePending = EditorGUILayout.ToggleLeft("Include pending in regular list", settings.includePending);
            float listsHeight = Mathf.Max(0, availableHeight - 54 - (pending.Count > 0 ? 22 : 0));
            float pendingHeight = pending.Count > 0 && settings.pendingReviewExpanded ? listsHeight * .5f : 0;
            float regularHeight = listsHeight - pendingHeight;
            if (pendingHeight > 0) DrawCardGrid(pending, ref pendingCardsScroll, "No pending combinations match these filters.", pendingHeight, availableWidth);
            string emptyMessage = filtered.Count == 0 ? "No combinations match these filters." : "No confirmed combinations match these filters.";
            DrawCardGrid(regular, ref regularCardsScroll, emptyMessage, regularHeight, availableWidth); EditorGUILayout.EndVertical();
        }
        void DrawCardGrid(List<CombinationRecord> cards, ref Vector2 scroll, string emptyMessage, float viewportHeight, float availableWidth)
        {
            viewportHeight = Mathf.Max(38, viewportHeight); var viewport = GUILayoutUtility.GetRect(availableWidth, viewportHeight, GUILayout.ExpandWidth(true), GUILayout.Height(viewportHeight));
            bool deselectClick = Event.current.type == EventType.MouseDown && Event.current.button == 0 && viewport.Contains(Event.current.mousePosition);
            drawnCardRects.Clear();
            int columns = Mathf.Max(1, Mathf.FloorToInt((availableWidth - 8) / 164)); int rowCount = (cards.Count + columns - 1) / columns;
            scroll = GUI.BeginScrollView(viewport, scroll, new Rect(0, 0, availableWidth - 16, rowCount * 150));
            int firstRow = Mathf.Clamp(Mathf.FloorToInt(scroll.y / 150), 0, rowCount); int lastRow = Mathf.Clamp(Mathf.CeilToInt((scroll.y + viewportHeight) / 150), firstRow, rowCount);
            if (cards.Count == 0) GUI.Label(new Rect(6, 6, Mathf.Max(100, availableWidth - 24), 30), emptyMessage, EditorStyles.miniLabel);
            else for (int i = firstRow * columns; i < Math.Min(cards.Count, lastRow * columns); i += columns)
                for (int j = 0; j < columns && i + j < cards.Count; j++) DrawCard(cards[i + j], new Rect(j * 164, i / columns * 150, 160, 142));
            GUI.EndScrollView();
            if (deselectClick && Event.current.type == EventType.MouseDown && settings.FindCombination(settings.selectedCombinationId) != null)
            {
                Vector2 contentPoint = Event.current.mousePosition - viewport.position + scroll;
                bool onCard = drawnCardRects.Any(r => r.Contains(contentPoint));
                bool onScrollbar = Event.current.mousePosition.x >= viewport.xMax - 16;
                if (!onCard && !onScrollbar) { settings.ClearCombinationSelection(); ClosePreview(); Save("Clear card selection"); Event.current.Use(); }
            }
        }
        void DrawCard(CombinationRecord c, Rect rect)
        {
            drawnCardRects.Add(rect);
            GUI.BeginGroup(rect);
            bool backgroundClick = Event.current.type == EventType.MouseDown && Event.current.button == 0 && new Rect(0, 0, 160, 142).Contains(Event.current.mousePosition);
            Color previousColor = GUI.color;
            bool subdued = c.decision == CombinationDecision.Disabled || c.decision == CombinationDecision.Pending && !c.recommendedEnabled;
            if (subdued) GUI.color = previousColor * new Color(.72f, .72f, .72f, 1f);
            GUIStyle cardStyle = c.id == settings.selectedCombinationId ? GUI.skin.FindStyle("selectionRect") ?? EditorStyles.helpBox : EditorStyles.helpBox;
            GUI.Box(new Rect(0, 0, 160, 142), GUIContent.none, cardStyle);
            string thumbnailLabel;
            var thumbnail = thumbnails.Get(c.id, settings.AvatarRoot, settings, c, out thumbnailLabel);
            bool imageSelected = GUI.Button(new Rect(6, 4, 148, 56), thumbnail, GUIStyle.none);
            GUI.Label(new Rect(4, 60, 152, 13), thumbnailLabel, EditorStyles.miniLabel);
            bool nameSelected = GUI.Button(new Rect(3, 73, 154, 20), settings.DisplayName(c), EditorStyles.boldLabel);
            if (imageSelected || nameSelected) { settings.SelectCombination(c.id); UpdateOpenPreview(c); Save("Select card preview"); }
            GUI.Label(new Rect(3, 94, 154, 14), Decision(c), EditorStyles.miniLabel);
            if (c.decision == CombinationDecision.Pending)
            {
                bool recommendation = GUI.Toggle(new Rect(3, 108, 154, 16), c.recommendedEnabled, c.recommendedEnabled ? "Recommend: Enabled" : "Recommend: Disabled", EditorStyles.miniButton);
                if (recommendation != c.recommendedEnabled && AvatarPresetSettings.SetPendingRecommendation(c, recommendation)) Save("Change pending recommendation");
                if (GUI.Button(new Rect(3, 124, 75, 16), "Enable")) Confirm(c, true);
                if (GUI.Button(new Rect(82, 124, 75, 16), "Disable")) Confirm(c, false);
            }
            else
            {
                bool enabled = c.decision == CombinationDecision.Enabled; bool next = GUI.Toggle(new Rect(3, 112, 154, 22), enabled, "Enabled");
                if (next != enabled) Confirm(c, next);
            }
            if (backgroundClick && Event.current.type == EventType.MouseDown)
            {
                settings.SelectCombination(c.id); UpdateOpenPreview(c); Save("Select card preview"); Event.current.Use();
            }
            GUI.color = previousColor; GUI.EndGroup();
        }
        void DrawDetail(CombinationRecord c)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            combinationDetailScroll = EditorGUILayout.BeginScrollView(combinationDetailScroll, GUILayout.ExpandHeight(true));
            EditorGUILayout.BeginHorizontal(); EditorGUILayout.LabelField("Selected card", EditorStyles.boldLabel, GUILayout.Width(95));
            EditorGUI.BeginChangeCheck(); c.nameOverride = EditorGUILayout.TextField("Name override", c.nameOverride, GUILayout.MinWidth(90));
            bool renamed = EditorGUI.EndChangeCheck();
            using (new EditorGUI.DisabledScope(string.IsNullOrWhiteSpace(c.nameOverride)))
                if (GUILayout.Button("Reset name", GUILayout.Width(82))) { AvatarPresetSettings.ResetNameToAutomatic(c); renamed = true; Save("Reset name override"); }
            EditorGUILayout.EndHorizontal();
            if (renamed) UpdateOpenPreview(c);
            EditorGUILayout.LabelField("Decision: " + Decision(c) + "    " + settings.FeatureComposition(c), EditorStyles.wordWrappedMiniLabel);
            if (c.decision == CombinationDecision.Pending)
            {
                bool recommendation = EditorGUILayout.ToggleLeft("Recommendation: " + (c.recommendedEnabled ? "Enabled" : "Disabled") + " (pending only)", c.recommendedEnabled);
                if (recommendation != c.recommendedEnabled && AvatarPresetSettings.SetPendingRecommendation(c, recommendation)) Save("Change pending recommendation");
            }
            if (GUILayout.Button(previewOpen ? "Close isolated Scene preview" : "Open isolated Scene preview · DEMO")) TogglePreview(c);
            if (previewOpen) EditorGUILayout.HelpBox("Scene view shows a disposable preview stage. Orbit, pan and zoom there; closing restores the previous stage.", MessageType.Info);
            EditorGUILayout.EndScrollView();
            EditorGUILayout.EndVertical();
        }
        static string Decision(CombinationRecord c) { return c.decision == CombinationDecision.Pending ? "PENDING · recommends " + (c.recommendedEnabled ? "Enabled" : "Disabled") : c.decision.ToString(); }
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
        void DrawPublish(Rect contentRect)
        {
            const float head = 76, foot = 54;
            var eligible = settings.combinations.Where(c => c.wasPresent && c.decision == CombinationDecision.Enabled).ToList();
            int pending = settings.combinations.Count(c => c.wasPresent && c.decision == CombinationDecision.Pending);
            int selectedAvatars = settings.platforms.Where(p => p.selected && IsEligible(p.combinationId)).Select(p => p.combinationId).Distinct().Count();
            int selectedOperations = settings.platforms.Count(p => p.selected && IsEligible(p.combinationId));
            var runOperations = settings.platforms.Where(p => settings.runPlatformKeys.Contains(DemoPipeline.RunPlatformKey(p))).ToList();
            int completed = runOperations.Count(p => p.upload == OperationStatus.Uploaded || p.build == OperationStatus.BuildFailed || p.upload == OperationStatus.UploadFailed || p.upload == OperationStatus.Canceled);
            GUI.BeginGroup(contentRect);
            GUILayout.BeginArea(new Rect(0, 0, contentRect.width, head), EditorStyles.toolbar);
            GUILayout.Label("Build & Publish · SIMULATED", EditorStyles.boldLabel);
            GUILayout.Label("Eligible avatars " + eligible.Count + "   Selected avatars " + selectedAvatars, EditorStyles.miniLabel);
            GUILayout.Label("Platform operations " + selectedOperations + " selected   Run " + completed + "/" + runOperations.Count + "   Pending excluded " + pending, EditorStyles.miniLabel);
            if (settings.sharedFailurePaused) GUILayout.Label("PAUSED · shared demo failure · Resume in footer", EditorStyles.boldLabel); GUILayout.EndArea();
            float tableHeight = Mathf.Max(0, contentRect.height - head - foot);
            GUILayout.BeginArea(new Rect(0, head, contentRect.width, tableHeight)); DrawTable(eligible, tableHeight); GUILayout.EndArea();
            GUILayout.BeginArea(new Rect(0, contentRect.height - foot, contentRect.width, foot), EditorStyles.toolbar); GUILayout.BeginHorizontal();
            if (GUILayout.Button("Targets ▾", EditorStyles.toolbarButton, GUILayout.Width(78))) SelectionMenu();
            if (GUILayout.Button("Reset", EditorStyles.toolbarButton, GUILayout.Width(58))) ResetSelections();
            if (GUILayout.Button("Failure ▾", EditorStyles.toolbarButton, GUILayout.Width(78))) FailureMenu();
            if (GUILayout.Button("Obsolete", EditorStyles.toolbarButton, GUILayout.Width(82))) { settings.showObsolete = !settings.showObsolete; Save("Toggle obsolete uploads"); }
            if (GUILayout.Button(followActiveRows ? "Following" : "Follow rows", EditorStyles.toolbarButton, GUILayout.Width(92))) followActiveRows = true;
            GUILayout.FlexibleSpace();
            if (settings.sharedFailurePaused && GUILayout.Button("Resume demo", GUILayout.Width(112))) { DemoPipeline.ResumeAfterSharedFailure(settings); Save("Resume shared demo run"); }
            if (DemoPipeline.HasWork(settings)) { if (GUILayout.Button("Cancel", GUILayout.Width(78))) { DemoPipeline.Cancel(settings); Save("Cancel simulation"); } }
            else using (new EditorGUI.DisabledScope(selectedOperations == 0))
                if (GUILayout.Button("Run demo", GUILayout.Width(Mathf.Min(150, contentRect.width * .24f)))) StartSimulation();
            GUILayout.EndHorizontal(); GUILayout.EndArea();
            GUI.EndGroup();
            if (settings.showObsolete) DrawObsolete();
        }
        void DrawTable(List<CombinationRecord> eligible, float height)
        {
            float width = position.width; bool errors = !string.IsNullOrEmpty(settings.errorCombinationId);
            float listWidth = PrototypeLayout.PublishListWidth(width, errors); float totalHeight = eligible.Count * 42;
            var pointer = Event.current.mousePosition;
            bool pointerInsideList = pointer.x >= 0 && pointer.x < listWidth && pointer.y >= 0 && pointer.y < height;
            if (pointerInsideList && Event.current.type == EventType.ScrollWheel) followActiveRows = false;
            if (pointerInsideList && pointer.x >= listWidth - 18 && (Event.current.type == EventType.MouseDown || Event.current.type == EventType.MouseDrag)) followActiveRows = false;
            if (followActiveRows)
            {
                int active = eligible.FindIndex(c => settings.platforms.Any(p => p.combinationId == c.id && (p.build == OperationStatus.Queued || p.build == OperationStatus.Building || p.upload == OperationStatus.Queued || p.upload == OperationStatus.Uploading || p.upload == OperationStatus.Verifying)));
                if (active >= 0)
                {
                    float rowTop = active * 42;
                    if (rowTop < tableScrollY || rowTop + 42 > tableScrollY + height - 34) tableScrollY = Mathf.Clamp(rowTop - Mathf.Max(0, height - 76), 0, Mathf.Max(0, totalHeight - (height - 34)));
                }
            }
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
            Rect rowViewport = PrototypeLayout.PublishRows(listWidth, height);
            float rowsHeight = rowViewport.height;
            var scroll = GUI.BeginScrollView(rowViewport, new Vector2(0, tableScrollY), new Rect(0, 0, contentWidth, totalHeight)); tableScrollY = scroll.y;
            Vector2Int visibleRows = PrototypeLayout.VisiblePublishRows(tableScrollY, rowsHeight, eligible.Count);
            for (int i = visibleRows.x; i < visibleRows.y; i++) DrawRow(eligible[i], i, contentWidth);
            GUI.EndScrollView(); if (errors) DrawError(new Rect(listWidth, 0, width - listWidth, height));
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
        void DrawError(Rect rect)
        {
            GUI.BeginGroup(rect, EditorStyles.helpBox);
            errorDetailScroll = GUILayout.BeginScrollView(errorDetailScroll, GUILayout.Height(Mathf.Max(80, rect.height - 4)));
            GUILayout.Label("Error details · DEMO", EditorStyles.boldLabel); var s = settings.FindPlatform(settings.errorCombinationId, settings.errorPlatform);
            if (s != null)
            {
                GUILayout.Label(settings.DisplayName(settings.FindCombination(s.combinationId)) + " / " + PlatformName(s.platform)); GUILayout.Label("Failed stage: " + (s.build == OperationStatus.BuildFailed ? "Build" : "Upload"));
                errorScroll = GUILayout.BeginScrollView(errorScroll, GUILayout.Height(75)); GUILayout.Label(s.error, EditorStyles.wordWrappedLabel); GUILayout.EndScrollView();
                var related = AvatarPresetSettings.Resolve(s.errorTargetId);
                GUILayout.Label("Related target: " + (related ? related.name : "not identifiable in demo"), EditorStyles.miniLabel);
                using (new EditorGUI.DisabledScope(!related))
                    if (GUILayout.Button("Select related source object")) Selection.activeGameObject = related;
                showRawLog = EditorGUILayout.Foldout(showRawLog, "Raw log", true);
                if (showRawLog) { errorScroll = GUILayout.BeginScrollView(errorScroll, GUILayout.Height(70)); GUILayout.TextArea(s.rawLog); GUILayout.EndScrollView(); }
                if (GUILayout.Button("Copy raw log")) EditorGUIUtility.systemCopyBuffer = s.rawLog; if (GUILayout.Button("Show raw log")) EditorUtility.DisplayDialog("Raw demo log", s.rawLog, "Close");
                GUILayout.Label("Retry keeps confirmed successful upload stages and requeues only unfinished work.", EditorStyles.wordWrappedMiniLabel);
                using (new EditorGUI.DisabledScope(DemoPipeline.HasWork(settings)))
                    if (GUILayout.Button("Retry failed / unfinished")) StartSimulation(true);
            }
            if (GUILayout.Button("Previous error")) NavigateError(-1); if (GUILayout.Button("Next error")) NavigateError(1); if (GUILayout.Button("Close")) settings.errorCombinationId = "";
            GUILayout.EndScrollView(); GUI.EndGroup();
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
