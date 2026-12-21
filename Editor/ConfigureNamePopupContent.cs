using System;
using UnityEditor;
using UnityEngine;

namespace UdonWorks.AvatarPresetUploader
{
    internal sealed class ConfigureNamePopupContent : PopupWindowContent
    {
        const string ControlName = "ConfigureNamePopupField";
        readonly string title;
        readonly Action<string> commit;
        string value;
        bool focusField = true;
        bool canceled;
        bool committed;
        internal EditorWindow PopupWindow { get; private set; }
        internal bool IsCommitted { get { return committed; } }
        internal string CurrentValue { get { return value; } }

        internal ConfigureNamePopupContent(string title, string initialValue, Action<string> commit)
        {
            this.title = title;
            value = initialValue ?? string.Empty;
            this.commit = commit;
        }

        public override Vector2 GetWindowSize()
        {
            return new Vector2(300f, EditorGUIUtility.singleLineHeight * 2f + EditorGUIUtility.standardVerticalSpacing * 3f);
        }

        public override void OnOpen()
        {
            PopupWindow = editorWindow;
        }

        public override void OnGUI(Rect rect)
        {
            var current = Event.current;
            if (current.type == EventType.KeyDown && current.keyCode == KeyCode.Escape)
            {
                canceled = true;
                current.Use();
                editorWindow.Close();
                return;
            }
            if (current.type == EventType.KeyDown && (current.keyCode == KeyCode.Return || current.keyCode == KeyCode.KeypadEnter))
            {
                Commit();
                current.Use();
                editorWindow.Close();
                return;
            }

            GUILayout.Space(2f);
            EditorGUILayout.LabelField(title, EditorStyles.miniBoldLabel);
            GUI.SetNextControlName(ControlName);
            value = EditorGUILayout.TextField(value);
            if (focusField)
            {
                EditorGUI.FocusTextInControl(ControlName);
                focusField = false;
            }
        }

        public override void OnClose()
        {
            if (!canceled) Commit();
        }

        void Commit()
        {
            if (committed) return;
            committed = true;
            commit(value);
        }
    }
}
