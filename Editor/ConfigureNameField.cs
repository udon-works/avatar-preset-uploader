using UnityEditor;
using UnityEngine;

namespace UdonWorks.AvatarPresetUploader
{
    internal static class ConfigureNameField
    {
        internal static string Draw(Rect rect, string controlName, string value, GUIStyle style = null)
        {
            GUI.SetNextControlName(controlName);
            return style == null
                ? EditorGUI.DelayedTextField(rect, value)
                : EditorGUI.DelayedTextField(rect, value, style);
        }

        internal static void DrawGroupBoundary(Rect rect)
        {
            GUI.Box(rect, GUIContent.none, EditorStyles.helpBox);
        }

        internal static void FinishConfigureEvent()
        {
            Event current = Event.current;
            if (current == null) return;

            string focusedControl = GUI.GetNameOfFocusedControl();
            if (string.IsNullOrEmpty(focusedControl) ||
                (!focusedControl.StartsWith("ConfigureGroupName_") && !focusedControl.StartsWith("ConfigureOptionName_")))
                return;

            if (current.rawType == EventType.MouseDown && current.type == EventType.MouseDown && current.button == 0)
            {
                // Let DelayedTextField's normal focus-out command commit its current edit.
                GUI.FocusControl(null);
            }
            else if (current.rawType == EventType.KeyDown &&
                (current.keyCode == KeyCode.Return || current.keyCode == KeyCode.KeypadEnter || current.keyCode == KeyCode.Escape))
            {
                GUI.FocusControl(null);
            }
        }
    }
}
