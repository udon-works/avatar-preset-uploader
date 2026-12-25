using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace UdonWorks.AvatarPresetUploader
{
    internal sealed class PublishDeletionConfirmationWindow : EditorWindow
    {
        readonly List<string> deletionNames = new List<string>();
        Action<bool> completed;
        Vector2 namesScroll;
        int uploadCount;
        bool resolved;
        internal Rect CancelButtonRectForTests { get; private set; }
        internal Rect ConfirmButtonRectForTests { get; private set; }

        internal static void ShowConfirmation(IList<string> names, int uploads, Action<bool> callback)
        {
            var window = CreateInstance<PublishDeletionConfirmationWindow>();
            window.titleContent = new GUIContent("Confirm simulated deletions");
            window.minSize = new Vector2(390f, 280f);
            window.position = new Rect(0f, 0f, 520f, 390f);
            if (names != null) window.deletionNames.AddRange(names);
            window.uploadCount = uploads;
            window.completed = callback;
            window.ShowModalUtility();
        }

        void OnGUI()
        {
            EditorGUILayout.LabelField("Confirm avatar-wide deletions · SIMULATION", EditorStyles.boldLabel);
            EditorGUILayout.LabelField(deletionNames.Count + " deletion(s) across all platforms · " + uploadCount + " upload(s)",
                EditorStyles.wordWrappedLabel);
            EditorGUILayout.LabelField("Only the listed avatar identities are included. Cancel leaves the selection and operation snapshot unchanged. No SDK or network operation will occur.",
                EditorStyles.wordWrappedMiniLabel);
            EditorGUILayout.Space(4f);
            EditorGUILayout.LabelField("Selected avatars", EditorStyles.boldLabel);

            Rect viewport = GUILayoutUtility.GetRect(0f, 120f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            float contentWidth = Mathf.Max(1f, viewport.width - 18f);
            float contentHeight = 0f;
            var itemHeights = new float[deletionNames.Count];
            for (int index = 0; index < deletionNames.Count; index++)
            {
                itemHeights[index] = Mathf.Max(EditorGUIUtility.singleLineHeight,
                    EditorStyles.wordWrappedLabel.CalcHeight(new GUIContent(deletionNames[index]), contentWidth - 12f));
                contentHeight += itemHeights[index] + 4f;
            }
            namesScroll = GUI.BeginScrollView(viewport, namesScroll,
                new Rect(0f, 0f, contentWidth, Mathf.Max(viewport.height, contentHeight)), false, false);
            float y = 0f;
            for (int index = 0; index < deletionNames.Count; index++)
            {
                Rect item = new Rect(0f, y, contentWidth, itemHeights[index] + 2f);
                if (index % 2 == 0)
                    EditorGUI.DrawRect(item, EditorGUIUtility.isProSkin
                        ? new Color(.8f, .8f, .8f, .08f)
                        : new Color(.12f, .24f, .38f, .055f));
                GUI.Label(new Rect(item.x + 6f, item.y + 1f, item.width - 12f, item.height - 2f),
                    deletionNames[index], EditorStyles.wordWrappedLabel);
                y += itemHeights[index] + 4f;
            }
            GUI.EndScrollView();

            EditorGUILayout.BeginHorizontal();
            GUILayout.FlexibleSpace();
            bool cancel = GUILayout.Button("Cancel", GUILayout.Width(96f));
            CancelButtonRectForTests = GUILayoutUtility.GetLastRect();
            bool confirm = GUILayout.Button("Confirm deletions", GUILayout.Width(140f));
            ConfirmButtonRectForTests = GUILayoutUtility.GetLastRect();
            EditorGUILayout.EndHorizontal();
            if (cancel) Resolve(false);
            else if (confirm) Resolve(true);
        }

        void Resolve(bool confirmed)
        {
            if (resolved) return;
            resolved = true;
            Action<bool> callback = completed;
            completed = null;
            PublishDeletionConfirmationWindow window = this;
            EditorApplication.delayCall += () =>
            {
                if (window) window.Close();
                callback?.Invoke(confirmed);
            };
        }

        void OnDisable()
        {
            if (resolved) return;
            resolved = true;
            Action<bool> callback = completed;
            completed = null;
            EditorApplication.delayCall += () => callback?.Invoke(false);
        }
    }
}
