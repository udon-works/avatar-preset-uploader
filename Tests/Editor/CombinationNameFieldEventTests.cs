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
        internal float lineHeight;
        internal string focusedName;
        internal bool nativeTextVisible;
        internal bool wrappedLabelVisible;
        internal int nameControlId;
        internal readonly List<int> focusedControlIds = new List<int>();
        internal readonly List<int> visibleTextRendererCounts = new List<int>();
        internal readonly List<float> nameHeights = new List<float>();
        internal readonly List<string> eventTrace = new List<string>();

        void OnGUI()
        {
            Event currentEvent = Event.current;
            string rawType = currentEvent.rawType.ToString();
            string eventType = currentEvent.type.ToString();
            int character = currentEvent.character;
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
            focusedName = GUI.GetNameOfFocusedControl();
            if (focusedName == ControlName)
            {
                nameControlId = GUIUtility.keyboardControl;
                focusedControlIds.Add(nameControlId);
            }
            eventTrace.Add("raw=" + rawType + " type=" + eventType + " char=" + character +
                " postType=" + currentEvent.type + " focus=" + focusedName + " keyboard=" + GUIUtility.keyboardControl +
                " nameId=" + nameControlId);
            if (eventTrace.Count > 160) eventTrace.RemoveAt(0);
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
                Assert.That(window.value, Is.EqualTo(originalName + "!"), TraceMessage(window));
                Undo.PerformUndo();
                Assert.That(window.value, Is.EqualTo(originalName), TraceMessage(window));

                yield return ClickField(window);
                yield return TypeCharacter(window, '!');
                yield return Press(window, KeyCode.Escape);
                Assert.That(window.value, Is.EqualTo(originalName), TraceMessage(window));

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

        static IEnumerator TypeCharacter(CombinationNameFieldEventWindow window, char value)
        {
            window.SendEvent(Event.KeyboardEvent("end"));
            yield return null;
            Assert.That(window.focusedName, Is.EqualTo(CombinationNameFieldEventWindow.ControlName), TraceMessage(window));
            Assert.That(window.nameControlId, Is.GreaterThan(0), TraceMessage(window));
            window.SendEvent(new Event { type = EventType.KeyDown, character = value, keyCode = KeyCode.None });
            yield return null;
            Assert.That(window.focusedName, Is.EqualTo(CombinationNameFieldEventWindow.ControlName), TraceMessage(window));
            Assert.That(window.nameControlId, Is.GreaterThan(0), TraceMessage(window));
            Assert.That(window.eventTrace.Exists(entry => entry.Contains("raw=KeyDown") &&
                entry.Contains("char=" + (int)value)), Is.True, TraceMessage(window));
        }

        static string TraceMessage(CombinationNameFieldEventWindow window)
        {
            return "GUI event trace:\n" + string.Join("\n", window.eventTrace.ToArray());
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
