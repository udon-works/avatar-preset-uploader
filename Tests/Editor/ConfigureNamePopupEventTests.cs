using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;
using UnityEngine.TestTools;

namespace UdonWorks.AvatarPresetUploader.Tests
{
    internal sealed class ConfigureNamePopupEventWindow : EditorWindow
    {
        internal AvatarPresetSettings settings;
        internal FeatureGroup group;
        internal PresetOption option;
        internal bool editOption;
        internal ConfigureNamePopupContent content;
        internal Rect nameRect;
        ReorderableList groupList;
        ReorderableList optionList;
        string queuedTitle;
        string queuedValue;
        System.Action<string> queuedCommit;

        void OnGUI()
        {
            EnsureLists();
            var list = editOption ? optionList : groupList;
            list.DoList(new Rect(0f, 0f, position.width, list.GetHeight()));
            if (queuedCommit == null) return;
            content = new ConfigureNamePopupContent(queuedTitle, queuedValue, queuedCommit);
            PopupWindow.Show(nameRect, content);
            queuedCommit = null;
        }

        void EnsureLists()
        {
            if (groupList != null) return;
            groupList = CreateNameList(new System.Collections.Generic.List<FeatureGroup> { group }, false);
            optionList = CreateNameList(group.options, true);
        }

        ReorderableList CreateNameList(System.Collections.IList items, bool isOption)
        {
            var list = new ReorderableList(items, isOption ? typeof(PresetOption) : typeof(FeatureGroup), true, false, false, false);
            list.headerHeight = 0f;
            list.footerHeight = 0f;
            list.elementHeight = 24f;
            list.drawElementCallback = (rect, index, active, focused) =>
            {
                string label = isOption ? option.name : group.name;
                nameRect = new Rect(rect.x + 18f, rect.y, rect.width - 20f, rect.height);
                if (!GUI.Button(nameRect, label, EditorStyles.textField)) return;
                queuedTitle = isOption ? "Rename option" : "Rename group";
                queuedValue = label;
                bool renameOption = isOption;
                string actionTitle = queuedTitle;
                queuedCommit = value => ConfigureEditorActions.Commit(settings, actionTitle, () =>
                {
                    if (renameOption) option.name = value;
                    else group.name = value;
                });
            };
            return list;
        }
    }

    public sealed class ConfigureNamePopupEventTests
    {
        [UnityTest, Explicit("Requires an interactive Unity Editor GUI to dispatch EditorWindow.SendEvent input.")]
        public IEnumerator SendEventClickTypeAndEnterCommitGroupAndOptionNames()
        {
            var settings = ScriptableObject.CreateInstance<AvatarPresetSettings>();
            var group = new FeatureGroup { name = "Group" };
            var option = new PresetOption { name = "Option" };
            group.options.Add(option);
            settings.groups.Add(group);
            var window = ScriptableObject.CreateInstance<ConfigureNamePopupEventWindow>();
            window.settings = settings;
            window.group = group;
            window.option = option;
            window.position = new Rect(200f, 200f, 260f, 80f);

            try
            {
                window.ShowUtility();
                window.Repaint();
                yield return null;

                yield return ClickNameButton(window);
                yield return TypeCharacterAndCommit(window.content, 'G');
                Assert.That(group.name, Is.EqualTo("GroupG"), "The actual popup control commits the group name through EditorWindow.SendEvent.");

                window.editOption = true;
                window.Repaint();
                yield return null;
                yield return ClickNameButton(window);
                yield return TypeCharacterAndClose(window.content, 'O');
                Assert.That(option.name, Is.EqualTo("OptionO"), "The same event flow commits the option name.");

                window.editOption = false;
                window.Repaint();
                yield return null;
                yield return ClickNameButton(window);
                window.content.PopupWindow.SendEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.End });
                yield return null;
                window.content.PopupWindow.SendEvent(Event.KeyboardEvent("X"));
                yield return null;
                Assert.That(window.content.CurrentValue, Is.EqualTo("GroupGX"), "Typing reaches the native text field while it is outside the ReorderableList.");
                window.content.PopupWindow.SendEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.Escape });
                yield return null;
                Assert.That(group.name, Is.EqualTo("GroupG"), "Escape cancels the popup draft without changing the model.");
            }
            finally
            {
                if (window.content != null && window.content.PopupWindow != null) window.content.PopupWindow.Close();
                window.Close();
                Undo.ClearAll();
                Object.DestroyImmediate(window);
                Object.DestroyImmediate(settings);
            }
        }

        static IEnumerator ClickNameButton(ConfigureNamePopupEventWindow window)
        {
            window.content = null;
            var point = window.nameRect.center;
            var down = new Event { type = EventType.MouseDown, mousePosition = point, button = 0 };
            var up = new Event { type = EventType.MouseUp, mousePosition = point, button = 0 };
            window.SendEvent(down);
            window.SendEvent(up);
            for (int frame = 0; frame < 60 && (window.content == null || window.content.PopupWindow == null); frame++)
                yield return null;
            Assert.That(window.content, Is.Not.Null, "The name button click opens the native rename popup.");
            Assert.That(window.content.PopupWindow, Is.Not.Null, "The popup has a live EditorWindow to receive keyboard input.");
            yield return null;
        }

        static IEnumerator TypeCharacterAndCommit(ConfigureNamePopupContent content, char character)
        {
            Assert.That(content.PopupWindow, Is.Not.Null);
            content.PopupWindow.SendEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.End });
            yield return null;
            content.PopupWindow.SendEvent(Event.KeyboardEvent(character.ToString()));
            yield return null;
            content.PopupWindow.SendEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.Return, character = '\n' });
            for (int frame = 0; frame < 60 && !content.IsCommitted; frame++)
                yield return null;
            Assert.That(content.IsCommitted, Is.True, "Enter commits the popup value.");
        }

        static IEnumerator TypeCharacterAndClose(ConfigureNamePopupContent content, char character)
        {
            Assert.That(content.PopupWindow, Is.Not.Null);
            content.PopupWindow.SendEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.End });
            yield return null;
            content.PopupWindow.SendEvent(Event.KeyboardEvent(character.ToString()));
            yield return null;
            content.PopupWindow.Close();
            Assert.That(content.IsCommitted, Is.True, "Closing the popup commits its current value on focus loss.");
        }
    }
}
