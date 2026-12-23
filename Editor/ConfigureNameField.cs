using System;
using System.Collections.Generic;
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
        }
    }

    internal static class CombinationNameField
    {
        static readonly List<Rect> combinationFieldRects = new List<Rect>();
        static GUIStyle transparentStyle;
        static bool transparentStyleProSkin;

        internal static void BeginCombinationEvent() => combinationFieldRects.Clear();

        internal static string Draw(Rect rect, string controlName, string value,
            out bool nativeTextVisible, out bool wrappedLabelVisible)
        {
            combinationFieldRects.Add(GUIUtility.GUIToScreenRect(rect));
            nativeTextVisible = GUI.GetNameOfFocusedControl() == controlName;
            wrappedLabelVisible = !nativeTextVisible;
            GUIStyle style = nativeTextVisible ? EditorStyles.textField : TransparentTextFieldStyle();
            GUI.SetNextControlName(controlName);
            string next = EditorGUI.DelayedTextField(rect, value, style);
            if (wrappedLabelVisible)
                GUI.Label(rect, new GUIContent(value, value), EditorStyles.wordWrappedLabel);
            return next;
        }

        internal static bool FinishCombinationEvent(string focusedControlAtEventStart,
            EventType rawEventTypeAtEventStart, int buttonAtEventStart, Vector2 mousePositionAtEventStart)
        {
            if (string.IsNullOrEmpty(focusedControlAtEventStart) ||
                !focusedControlAtEventStart.StartsWith("CombinationName_", StringComparison.Ordinal))
                return false;

            if (rawEventTypeAtEventStart != EventType.MouseDown || buttonAtEventStart != 0) return false;
            Vector2 mouse = GUIUtility.GUIToScreenPoint(mousePositionAtEventStart);
            for (int i = 0; i < combinationFieldRects.Count; i++)
                if (combinationFieldRects[i].Contains(mouse)) return false;
            GUI.FocusControl(null);
            return true;
        }

        static GUIStyle TransparentTextFieldStyle()
        {
            if (transparentStyle == null || transparentStyleProSkin != EditorGUIUtility.isProSkin)
            {
                transparentStyle = new GUIStyle(EditorStyles.textField);
                SetTransparentText(transparentStyle.normal);
                SetTransparentText(transparentStyle.hover);
                SetTransparentText(transparentStyle.active);
                SetTransparentText(transparentStyle.focused);
                SetTransparentText(transparentStyle.onNormal);
                SetTransparentText(transparentStyle.onHover);
                SetTransparentText(transparentStyle.onActive);
                SetTransparentText(transparentStyle.onFocused);
                transparentStyleProSkin = EditorGUIUtility.isProSkin;
            }
            return transparentStyle;
        }

        static void SetTransparentText(GUIStyleState state)
        {
            if (state != null) state.textColor = Color.clear;
        }
    }
}
