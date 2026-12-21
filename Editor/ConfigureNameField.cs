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
    }
}
