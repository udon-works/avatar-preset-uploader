using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.TestTools;

namespace UdonWorks.AvatarPresetUploader.Tests
{
    internal sealed class ConfigureInlineNameEventWindow : EditorWindow
    {
        const float Line = 20f;
        const float Spacing = 2f;
        internal AvatarPresetSettings settings;
        internal readonly Dictionary<string, Rect> groupRows = new Dictionary<string, Rect>();
        internal readonly Dictionary<string, Rect> optionRows = new Dictionary<string, Rect>();
        internal readonly Dictionary<string, Rect> nameRects = new Dictionary<string, Rect>();
        internal readonly List<string> eventTrace = new List<string>();
        internal readonly List<string> structuralTrace = new List<string>();
        internal readonly List<int> focusedControlIds = new List<int>();
        internal string focusedName;
        internal Rect blankRect;
        internal string GroupViewOrder { get { return string.Join(",", groupView.Select(group => group.id).ToArray()); } }
        readonly List<FeatureGroup> groupView = new List<FeatureGroup>();
        readonly Dictionary<string, List<PresetOption>> optionViews = new Dictionary<string, List<PresetOption>>();
        readonly Dictionary<string, ReorderableList> optionLists = new Dictionary<string, ReorderableList>();
        ReorderableList groupList;

        internal void Initialize(AvatarPresetSettings value)
        {
            settings = value;
            RefreshViews();
        }

        void OnEnable() { Undo.undoRedoPerformed += OnUndoRedo; }
        void OnDisable() { Undo.undoRedoPerformed -= OnUndoRedo; }

        void OnUndoRedo()
        {
            if (!settings) return;
            CaptureStructuralState("Undo callback before reconcile");
            CombinationEngine.Reconcile(settings);
            CombinationEngine.SyncObsoleteUploads(settings);
            CaptureStructuralState("Undo callback after reconcile");
            RefreshViews();
        }

        string SettingsGroupOrder { get { return string.Join(",", settings.groups.Select(group => group.id).ToArray()); } }
        void CaptureStructuralState(string point)
        {
            var view = groupList == null ? null : groupList.list as List<FeatureGroup>;
            var viewOrder = view == null ? "unavailable" : string.Join(",", view.Select(group => group.id).ToArray());
            var itemReferencesMatchById = view != null && settings.groups.All(modelGroup =>
                view.Any(viewGroup => viewGroup.id == modelGroup.id && object.ReferenceEquals(viewGroup, modelGroup)));
            structuralTrace.Add(point + " model=" + SettingsGroupOrder + " view=" + viewOrder +
                " serialized=" + SerializedGroupOrder + " sameList=" + object.ReferenceEquals(view, settings.groups) +
                " itemRefsMatchById=" + itemReferencesMatchById + " undoGroup=" + Undo.GetCurrentGroup() +
                " undoName=" + Undo.GetCurrentGroupName());
        }

        string SerializedGroupOrder
        {
            get
            {
                var serialized = new SerializedObject(settings);
                serialized.Update();
                var groups = serialized.FindProperty("groups");
                var ids = new string[groups.arraySize];
                for (int i = 0; i < groups.arraySize; i++)
                    ids[i] = groups.GetArrayElementAtIndex(i).FindPropertyRelative("id").stringValue;
                return string.Join(",", ids);
            }
        }

        void OnGUI()
        {
            groupRows.Clear();
            optionRows.Clear();
            nameRects.Clear();
            var groupRail = new Rect(0f, 0f, ReorderableList.Defaults.dragHandleWidth, groupList.GetHeight());
            groupList.DoList(groupRail);
            foreach (var group in groupView)
            {
                Rect row;
                if (!groupRows.TryGetValue(group.id, out row)) continue;
                var optionsList = optionLists[group.id];
                optionsList.DoList(new Rect(ReorderableList.Defaults.dragHandleWidth + 12f,
                    row.y + ConfigureListLayout.GroupVerticalInset + Line + Spacing,
                    ReorderableList.Defaults.dragHandleWidth, optionsList.GetHeight()));
            }
            foreach (var group in groupView)
            {
                Rect row;
                if (!groupRows.TryGetValue(group.id, out row)) continue;
                DrawGroupContent(group, row);
            }
            blankRect = new Rect(400f, position.height - 34f, 120f, 24f);
            ConfigureNameField.FinishConfigureEvent();
            focusedName = GUI.GetNameOfFocusedControl();
            if (!string.IsNullOrEmpty(focusedName)) focusedControlIds.Add(GUIUtility.keyboardControl);
            string trace = Event.current.rawType + "/" + Event.current.type + " focused=" + focusedName +
                " keyboard=" + GUIUtility.keyboardControl + " hot=" + GUIUtility.hotControl +
                " groupList=" + groupList.HasKeyboardControl();
            eventTrace.Add(trace);
            if (eventTrace.Count > 120) eventTrace.RemoveAt(0);
        }

        ReorderableList CreateGroupList()
        {
            var list = new ReorderableList(groupView, typeof(FeatureGroup), true, false, false, false);
            list.headerHeight = 3f;
            list.footerHeight = 0f;
            list.showDefaultBackground = false;
            list.elementHeightCallback = index =>
            {
                if (index < 0 || index >= groupView.Count) return Line;
                return ConfigureListLayout.GroupHeight(Line, Spacing,
                    optionLists[groupView[index].id].GetHeight(), true) + ConfigureListLayout.GroupInterItemGap;
            };
            list.drawElementBackgroundCallback = (rect, index, active, focused) => { };
            list.drawElementCallback = CaptureGroup;
            list.onReorderCallbackWithDetails = (reordered, oldIndex, newIndex) =>
            {
                if (oldIndex != newIndex)
                {
                    CaptureStructuralState("Reorder callback before commit indices=" + oldIndex + "->" + newIndex);
                    ConfigureEditorActions.Commit(settings, "Reorder group", () => ConfigureEditorActions.Move(settings.groups, oldIndex, newIndex));
                    CaptureStructuralState("Reorder callback after commit");
                }
            };
            return list;
        }

        ReorderableList CreateOptionList(string groupId)
        {
            var view = optionViews[groupId];
            var list = new ReorderableList(view, typeof(PresetOption), true, false, false, false);
            list.headerHeight = 3f;
            list.footerHeight = 0f;
            list.showDefaultBackground = false;
            list.elementHeight = Line + Spacing;
            list.drawElementBackgroundCallback = (rect, index, active, focused) => { };
            list.drawElementCallback = (rect, index, active, focused) =>
            {
                if (index < 0 || index >= view.Count) return;
                optionRows[view[index].id] = new Rect(ReorderableList.Defaults.dragHandleWidth + 12f,
                    rect.y, ReorderableList.Defaults.dragHandleWidth, rect.height);
            };
            list.onReorderCallbackWithDetails = (reordered, oldIndex, newIndex) =>
            {
                var group = settings.FindGroup(groupId);
                if (group != null && oldIndex != newIndex)
                    ConfigureEditorActions.Commit(settings, "Reorder option", () => ConfigureEditorActions.Move(group.options, oldIndex, newIndex));
            };
            return list;
        }

        void CaptureGroup(Rect rect, int index, bool active, bool focused)
        {
            if (index < 0 || index >= groupView.Count) return;
            var group = groupView[index];
            groupRows[group.id] = new Rect(0f, rect.y, ReorderableList.Defaults.dragHandleWidth, rect.height);
        }

        void DrawGroupContent(FeatureGroup group, Rect handleRect)
        {
            ConfigureNameField.DrawGroupBoundary(new Rect(handleRect.x, handleRect.y, position.width - 4f, handleRect.height));
            var nameRect = new Rect(ReorderableList.Defaults.dragHandleWidth + 18f,
                handleRect.y + ConfigureListLayout.GroupVerticalInset,
                position.width - ReorderableList.Defaults.dragHandleWidth - 220f, Line);
            nameRects["ConfigureGroupName_" + group.id] = nameRect;
            string nextName = ConfigureNameField.Draw(nameRect, "ConfigureGroupName_" + group.id, group.name, EditorStyles.textField);
            if (nextName != group.name)
                ConfigureEditorActions.Commit(settings, "Rename group", () => settings.FindGroup(group.id).name = nextName);

            var view = optionViews[group.id];
            foreach (var option in view)
            {
                Rect optionRow;
                if (!optionRows.TryGetValue(option.id, out optionRow)) continue;
                var optionRect = new Rect(ReorderableList.Defaults.dragHandleWidth + 12f + ReorderableList.Defaults.dragHandleWidth + 18f,
                    optionRow.y, position.width - 120f, Line);
                nameRects["ConfigureOptionName_" + option.id] = optionRect;
                string nextOptionName = ConfigureNameField.Draw(optionRect, "ConfigureOptionName_" + option.id, option.name);
                if (nextOptionName != option.name)
                    ConfigureEditorActions.Commit(settings, "Rename option", () => settings.FindOption(option.id).name = nextOptionName);
            }
        }

        void RefreshViews()
        {
            if (!settings) return;
            groupView.Clear();
            groupView.AddRange(settings.groups);
            optionViews.Clear();
            optionLists.Clear();
            foreach (var group in settings.groups)
            {
                var view = new List<PresetOption>(group.options);
                optionViews.Add(group.id, view);
                optionLists.Add(group.id, CreateOptionList(group.id));
            }
            groupList = CreateGroupList();
            Repaint();
        }
    }

    public sealed class ConfigureInlineNameFieldEventTests
    {
        [UnityTest, Explicit("Requires an interactive Unity Editor GUI to dispatch EditorWindow.SendEvent input.")]
        public IEnumerator InlineNamesKeepFocusCommitCancelUndoRedoAndReorder()
        {
            var settings = ScriptableObject.CreateInstance<AvatarPresetSettings>();
            var first = new FeatureGroup { name = "First" };
            var firstOption = new PresetOption { name = "First option" };
            var secondOption = new PresetOption { name = "Second option" };
            first.options.Add(firstOption);
            first.options.Add(secondOption);
            var second = new FeatureGroup { name = "Second" };
            second.options.Add(new PresetOption { name = "Other option" });
            settings.groups.Add(first);
            settings.groups.Add(second);

            var window = ScriptableObject.CreateInstance<ConfigureInlineNameEventWindow>();
            window.position = new Rect(200f, 160f, 620f, 500f);
            window.Initialize(settings);
            try
            {
                window.ShowUtility();
                window.Focus();
                window.position = new Rect(200f, 160f, 620f, 500f);
                window.Repaint();
                yield return null;

                string groupControl = "ConfigureGroupName_" + first.id;
                yield return ClickField(window, groupControl);
                Assert.That(window.focusedName, Is.EqualTo(groupControl), TraceMessage(window));
                yield return TypeCharacter(window, 'A', groupControl);
                yield return TypeCharacter(window, 'B', groupControl);
                Assert.That(window.focusedName, Is.EqualTo(groupControl), "Keyboard focus remains on the inline group field across frames.\n" + TraceMessage(window));
                Assert.That(window.focusedControlIds.Count, Is.GreaterThan(1), TraceMessage(window));
                Assert.That(window.focusedControlIds.Distinct().Count(), Is.EqualTo(1), "The named inline field keeps one control ID across repaint and input events.\n" + TraceMessage(window));
                Assert.That(window.focusedControlIds[0], Is.GreaterThan(0), TraceMessage(window));
                yield return Press(window, KeyCode.Return);
                Assert.That(settings.FindGroup(first.id).name, Is.EqualTo("FirstAB"), TraceMessage(window));
                Undo.PerformUndo();
                Assert.That(settings.FindGroup(first.id).name, Is.EqualTo("First"), TraceMessage(window));
                Undo.PerformRedo();
                Assert.That(settings.FindGroup(first.id).name, Is.EqualTo("FirstAB"), TraceMessage(window));

                string optionControl = "ConfigureOptionName_" + firstOption.id;
                yield return ClickField(window, optionControl);
                Assert.That(window.focusedName, Is.EqualTo(optionControl), TraceMessage(window));
                yield return TypeCharacter(window, 'X', optionControl);
                yield return TypeCharacter(window, 'Y', optionControl);
                yield return ClickOutside(window);
                Assert.That(settings.FindOption(firstOption.id).name, Is.EqualTo("First optionXY"), TraceMessage(window));
                Assert.That(window.focusedName, Is.Empty, "An unconsumed blank-area click commits and clears inline name focus.\n" + TraceMessage(window));
                Undo.PerformUndo();
                Assert.That(settings.FindOption(firstOption.id).name, Is.EqualTo("First option"), TraceMessage(window));
                Undo.PerformRedo();
                Assert.That(settings.FindOption(firstOption.id).name, Is.EqualTo("First optionXY"), TraceMessage(window));

                optionControl = "ConfigureOptionName_" + firstOption.id;
                yield return ClickField(window, optionControl);
                yield return TypeCharacter(window, 'Z', optionControl);
                yield return Press(window, KeyCode.Escape);
                Assert.That(settings.FindOption(firstOption.id).name, Is.EqualTo("First optionXY"), "Escape cancels the inline draft.\n" + TraceMessage(window));

                yield return ClickField(window, "ConfigureGroupName_" + second.id);
                yield return TypeCharacter(window, 'Q', "ConfigureGroupName_" + second.id);
                yield return ClickField(window, "ConfigureOptionName_" + firstOption.id);
                Assert.That(settings.FindGroup(second.id).name, Is.EqualTo("SecondQ"), "Clicking another name commits the previous field.\n" + TraceMessage(window));
                Assert.That(window.focusedName, Is.EqualTo("ConfigureOptionName_" + firstOption.id), "The newly clicked name receives focus.\n" + TraceMessage(window));
                yield return Press(window, KeyCode.Escape);

                yield return DragRow(window, window.groupRows[second.id], window.groupRows[first.id]);
                Assert.That(settings.groups.Select(group => group.id), Is.EqualTo(new[] { second.id, first.id }), "Group reordering commits from the native drag handles.\n" + TraceMessage(window));
                int reorderUndoGroup = Undo.GetCurrentGroup();
                string reorderUndoName = Undo.GetCurrentGroupName();
                window.CaptureStructuralState("Before Undo.PerformUndo");
                Undo.PerformUndo();
                window.CaptureStructuralState("After Undo.PerformUndo returned");
                Assert.That(settings.groups.Select(group => group.id), Is.EqualTo(new[] { first.id, second.id }),
                    "Group reorder Undo should restore the settings model. undoGroup=" + reorderUndoGroup +
                    " undoName=" + reorderUndoName + " view=" + window.GroupViewOrder + "\n" +
                    string.Join("\n", window.structuralTrace.ToArray()) + "\n" + TraceMessage(window));
                window.CaptureStructuralState("Before Undo.PerformRedo");
                Undo.PerformRedo();
                window.CaptureStructuralState("After Undo.PerformRedo returned");
                Assert.That(settings.groups.Select(group => group.id), Is.EqualTo(new[] { second.id, first.id }),
                    "Group reorder Redo should reapply the settings model. view=" + window.GroupViewOrder + "\n" +
                    string.Join("\n", window.structuralTrace.ToArray()) + "\n" + TraceMessage(window));

                window.Repaint();
                yield return null;
                yield return DragRow(window, window.optionRows[secondOption.id], window.optionRows[firstOption.id]);
                Assert.That(settings.FindGroup(first.id).options.Select(option => option.id),
                    Is.EqualTo(new[] { secondOption.id, firstOption.id }), "Nested option reordering remains available while names use native text controls.\n" + TraceMessage(window));
                Undo.PerformUndo();
                Assert.That(settings.FindGroup(first.id).options.Select(option => option.id), Is.EqualTo(new[] { firstOption.id, secondOption.id }));
                Undo.PerformRedo();
                Assert.That(settings.FindGroup(first.id).options.Select(option => option.id), Is.EqualTo(new[] { secondOption.id, firstOption.id }));
            }
            finally
            {
                window.Close();
                Undo.ClearAll();
                Object.DestroyImmediate(window);
                Object.DestroyImmediate(settings);
            }
        }

        static IEnumerator ClickField(ConfigureInlineNameEventWindow window, string controlName)
        {
            window.Repaint();
            yield return null;
            var rect = window.nameRects[controlName];
            yield return SendMouse(window, EventType.MouseDown, rect.center, Vector2.zero);
            yield return SendMouse(window, EventType.MouseUp, rect.center, Vector2.zero);
            yield return null;
        }

        static IEnumerator TypeCharacter(ConfigureInlineNameEventWindow window, char value, string controlName)
        {
            window.SendEvent(Event.KeyboardEvent("end"));
            yield return null;
            window.SendEvent(new Event { type = EventType.KeyDown, character = value, keyCode = KeyCode.None });
            yield return null;
            Assert.That(window.focusedName, Is.EqualTo(controlName), TraceMessage(window));
        }

        static IEnumerator Press(ConfigureInlineNameEventWindow window, KeyCode key)
        {
            window.SendEvent(new Event { type = EventType.KeyDown, keyCode = key, character = key == KeyCode.Return ? '\n' : '\0' });
            yield return null;
        }

        static IEnumerator ClickOutside(ConfigureInlineNameEventWindow window)
        {
            var point = window.blankRect.center;
            yield return SendMouse(window, EventType.MouseDown, point, Vector2.zero);
            yield return SendMouse(window, EventType.MouseUp, point, Vector2.zero);
            yield return null;
        }

        static IEnumerator DragRow(ConfigureInlineNameEventWindow window, Rect source, Rect destination)
        {
            var start = new Vector2(source.x + 10f, source.y + 11f);
            var end = new Vector2(destination.x + 10f, destination.y + 11f);
            yield return SendMouse(window, EventType.MouseDown, start, Vector2.zero);
            yield return SendMouse(window, EventType.MouseDrag, end, end - start);
            yield return SendMouse(window, EventType.MouseUp, end, Vector2.zero);
            yield return null;
        }

        static IEnumerator SendMouse(ConfigureInlineNameEventWindow window, EventType type, Vector2 position, Vector2 delta)
        {
            window.SendEvent(new Event { type = type, mousePosition = position, delta = delta, button = 0 });
            yield return null;
        }

        static string TraceMessage(ConfigureInlineNameEventWindow window)
        {
            return "GUI event trace:\n" + string.Join("\n", window.eventTrace.ToArray());
        }
    }
}
