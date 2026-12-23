using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace UdonWorks.AvatarPresetUploader.Tests
{
    internal sealed class CombinationNameFieldEventWindow : EditorWindow
    {
        internal const string ControlName = "CombinationName_pending_same-id";
        [SerializeField] internal string value = "日本語の長い名前を利用幅に合わせて折り返すテスト表示名です";
        internal Rect nameRect;
        internal Rect otherRect;
        internal float lineHeight;
        internal string focusedName;
        internal bool nativeTextVisible;
        internal bool wrappedLabelVisible;
        internal int nameControlId;
        internal readonly List<int> focusedControlIds = new List<int>();
        internal readonly List<int> visibleTextRendererCounts = new List<int>();
        internal readonly List<float> nameHeights = new List<float>();
        internal bool mouseDownFinishApplied;
        internal string mouseDownFinishTrace;

        void OnGUI()
        {
            EventType rawEventTypeAtEventStart = Event.current.rawType;
            int buttonAtEventStart = Event.current.button;
            Vector2 mousePositionAtEventStart = Event.current.mousePosition;
            string focusedAtEventStart = GUI.GetNameOfFocusedControl();
            CombinationNameField.BeginCombinationEvent();
            float width = Mathf.Max(80f, position.width - 24f);
            GUIStyle labelStyle = EditorStyles.wordWrappedLabel;
            lineHeight = Mathf.Max(18f, labelStyle.lineHeight);
            float nameWidth = Mathf.Max(1f, width - 44f);
            float height = PrototypeLayout.CombinationNameHeight(value, nameWidth,
                lineHeight,
                (text, availableWidth) => labelStyle.CalcHeight(new GUIContent(text), availableWidth));
            nameRect = new Rect(12f, 12f, nameWidth, height);
            string next = CombinationNameField.Draw(nameRect, ControlName, value,
                out nativeTextVisible, out wrappedLabelVisible);
            if (next != value)
            {
                Undo.RecordObject(this, "Edit combination name");
                value = next;
                Undo.FlushUndoRecordObjects();
            }
            otherRect = new Rect(12f, nameRect.yMax + 8f, 80f, 22f);
            GUI.Button(otherRect, "Other");
            bool focusOutApplied = CombinationNameField.FinishCombinationEvent(focusedAtEventStart,
                rawEventTypeAtEventStart, buttonAtEventStart, mousePositionAtEventStart);
            if (rawEventTypeAtEventStart == EventType.MouseDown)
            {
                mouseDownFinishApplied = focusOutApplied;
                mouseDownFinishTrace = Event.current.type + " raw=" + rawEventTypeAtEventStart + " start=" + focusedAtEventStart +
                    " current=" + GUI.GetNameOfFocusedControl() + " point=" +
                    GUIUtility.GUIToScreenPoint(Event.current.mousePosition) + " field=" +
                    GUIUtility.GUIToScreenRect(nameRect);
            }
            focusedName = GUI.GetNameOfFocusedControl();
            if (focusedName == ControlName)
            {
                nameControlId = GUIUtility.keyboardControl;
                focusedControlIds.Add(nameControlId);
            }
            visibleTextRendererCounts.Add((nativeTextVisible ? 1 : 0) + (wrappedLabelVisible ? 1 : 0));
            nameHeights.Add(height);
            if (visibleTextRendererCounts.Count > 160) visibleTextRendererCounts.RemoveAt(0);
            if (focusedControlIds.Count > 160) focusedControlIds.RemoveAt(0);
            if (nameHeights.Count > 160) nameHeights.RemoveAt(0);
        }
    }

    public sealed class CombinationNameFieldEventTests
    {
        [UnityTest, Explicit("Requires an interactive Unity Editor GUI to dispatch EditorWindow.SendEvent input.")]
        public IEnumerator ProductionNameRendererKeepsSingleTextAndDelayedEditAcrossEvents()
        {
            var window = ScriptableObject.CreateInstance<CombinationNameFieldEventWindow>();
            window.position = new Rect(160f, 140f, 360f, 300f);
            string originalName = window.value;
            try
            {
                window.ShowUtility();
                window.Focus();
                window.position = new Rect(160f, 140f, 360f, 300f);
                window.Repaint();
                yield return null;
                Assert.That(window.nameRect.height, Is.GreaterThan(window.lineHeight));
                Assert.That(window.visibleTextRendererCounts, Is.All.EqualTo(1));
                Assert.That(window.nativeTextVisible, Is.False);
                Assert.That(window.wrappedLabelVisible, Is.True);

                yield return ClickField(window);
                Assert.That(window.focusedName, Is.EqualTo(CombinationNameFieldEventWindow.ControlName));
                Assert.That(window.visibleTextRendererCounts, Is.All.EqualTo(1));
                Assert.That(window.nativeTextVisible, Is.True);
                Assert.That(window.wrappedLabelVisible, Is.False);
                yield return TypeCharacter(window, '!');
                yield return Press(window, KeyCode.Return);
                Assert.That(window.value, Is.EqualTo(originalName + "!"));
                Undo.PerformUndo();
                Assert.That(window.value, Is.EqualTo(originalName));

                yield return ClickField(window);
                yield return TypeCharacter(window, '!');
                yield return Press(window, KeyCode.Escape);
                Assert.That(window.value, Is.EqualTo(originalName));

                yield return ClickField(window);
                Assert.That(window.focusedName, Is.EqualTo(CombinationNameFieldEventWindow.ControlName),
                    "Escape cancels the pending draft; click explicitly to begin the next delayed edit.");
                yield return TypeCharacter(window, 'A');
                yield return Press(window, KeyCode.Return);
                Assert.That(window.value, Is.EqualTo(originalName + "A"));
                Assert.That(window.focusedControlIds, Is.Not.Empty);
                Assert.That(new HashSet<int>(window.focusedControlIds).Count, Is.EqualTo(1));
                Assert.That(window.visibleTextRendererCounts, Is.All.EqualTo(1));

                Undo.PerformUndo();
                Assert.That(window.value, Is.EqualTo(originalName));
                Undo.PerformRedo();
                Assert.That(window.value, Is.EqualTo(originalName + "A"));

                yield return ClickField(window);
                yield return TypeCharacter(window, 'B');
                yield return ClickOther(window);
                Assert.That(window.mouseDownFinishApplied, Is.True,
                    "Clicking another control should clear the focused combination field. " + window.mouseDownFinishTrace);
                Assert.That(window.value, Is.EqualTo(originalName + "AB"),
                    "Moving focus to another control commits the delayed name edit.");
                Assert.That(window.focusedName, Is.Not.EqualTo(CombinationNameFieldEventWindow.ControlName));
                Undo.PerformUndo();
                Assert.That(window.value, Is.EqualTo(originalName + "A"));
                Undo.PerformRedo();
                Assert.That(window.value, Is.EqualTo(originalName + "AB"));

                window.value = "短い名前";
                window.Repaint();
                yield return null;
                Assert.That(window.nameRect.height, Is.LessThanOrEqualTo(window.lineHeight + 2f));
                window.value = "日本語の長い名前を利用幅に合わせて折り返すテスト表示名ですA";
                window.Repaint();
                yield return null;

                window.position = new Rect(window.position.x, window.position.y, 700f, window.position.height);
                window.Repaint();
                yield return null;
                Assert.That(window.nameHeights[window.nameHeights.Count - 1], Is.LessThanOrEqualTo(window.nameHeights[0]));
                Assert.That(window.visibleTextRendererCounts, Is.All.EqualTo(1));
            }
            finally
            {
                window.Close();
                Undo.ClearAll();
                Object.DestroyImmediate(window);
            }
        }

        static IEnumerator ClickField(CombinationNameFieldEventWindow window)
        {
            var point = window.nameRect.center;
            yield return SendMouse(window, EventType.MouseDown, point);
            yield return SendMouse(window, EventType.MouseUp, point);
            yield return null;
        }

        static IEnumerator ClickOther(CombinationNameFieldEventWindow window)
        {
            var point = window.otherRect.center;
            yield return SendMouse(window, EventType.MouseDown, point);
            yield return SendMouse(window, EventType.MouseUp, point);
            yield return null;
        }

        static IEnumerator TypeCharacter(CombinationNameFieldEventWindow window, char value)
        {
            window.SendEvent(Event.KeyboardEvent("end"));
            yield return null;
            Assert.That(window.focusedName, Is.EqualTo(CombinationNameFieldEventWindow.ControlName));
            Assert.That(window.nameControlId, Is.GreaterThan(0));
            window.SendEvent(new Event { type = EventType.KeyDown, character = value, keyCode = KeyCode.None });
            yield return null;
            Assert.That(window.focusedName, Is.EqualTo(CombinationNameFieldEventWindow.ControlName));
            Assert.That(window.nameControlId, Is.GreaterThan(0));
        }

        static IEnumerator Press(CombinationNameFieldEventWindow window, KeyCode key)
        {
            window.SendEvent(new Event
            {
                type = EventType.KeyDown,
                keyCode = key,
                character = key == KeyCode.Return ? '\n' : '\0'
            });
            yield return null;
        }

        static IEnumerator SendMouse(CombinationNameFieldEventWindow window, EventType type, Vector2 position)
        {
            window.SendEvent(new Event { type = type, mousePosition = position, button = 0 });
            yield return null;
        }
    }
}
