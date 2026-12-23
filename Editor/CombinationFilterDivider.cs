using UnityEditor;
using UnityEngine;

namespace UdonWorks.AvatarPresetUploader
{
    internal sealed class CombinationFilterDivider
    {
        int controlId;
        bool dragging;
        float dragStartMouseX;
        float dragStartWidth;

        internal bool Draw(Rect rect, float windowWidth, ref float preferredWidthRatio, bool enabled)
        {
            controlId = GUIUtility.GetControlID(FocusType.Passive, rect);
            EditorGUIUtility.AddCursorRect(rect, MouseCursor.ResizeHorizontal, controlId);
            Color trackColor = EditorGUIUtility.isProSkin
                ? new Color(1f, 1f, 1f, .035f)
                : new Color(0f, 0f, 0f, .035f);
            Color gripColor = EditorGUIUtility.isProSkin
                ? new Color(.75f, .75f, .75f, .4f)
                : new Color(.2f, .2f, .2f, .35f);
            EditorGUI.DrawRect(rect, trackColor);
            float gripHeight = Mathf.Min(34f, Mathf.Max(18f, rect.height * .22f));
            EditorGUI.DrawRect(new Rect(rect.center.x - 1f, rect.center.y - gripHeight * .5f,
                2f, gripHeight), gripColor);

            Event current = Event.current;
            if (current == null) return false;
            if (enabled && current.type == EventType.MouseDown && current.button == 0 && rect.Contains(current.mousePosition))
            {
                dragging = true;
                dragStartMouseX = current.mousePosition.x;
                dragStartWidth = PrototypeLayout.CombinationFilterPanelWidth(windowWidth, true, preferredWidthRatio);
                GUIUtility.hotControl = controlId;
                current.Use();
                return false;
            }
            if (!dragging || GUIUtility.hotControl != controlId) return false;
            if (current.type == EventType.MouseDrag)
            {
                bool changed = ApplyDragDelta(windowWidth, dragStartWidth,
                    current.mousePosition.x - dragStartMouseX, ref preferredWidthRatio);
                current.Use();
                return changed;
            }
            if (current.type == EventType.MouseUp)
            {
                dragging = false;
                GUIUtility.hotControl = 0;
                current.Use();
            }
            return false;
        }

        internal static bool ApplyDragDelta(float windowWidth, float dragStartWidth, float mouseDelta,
            ref float preferredWidthRatio)
        {
            float requestedWidth = dragStartWidth + mouseDelta;
            float clampedWidth = PrototypeLayout.ClampCombinationFilterPanelWidth(windowWidth, requestedWidth);
            float nextRatio = windowWidth > 0f ? clampedWidth / windowWidth : .24f;
            bool changed = !Mathf.Approximately(preferredWidthRatio, nextRatio);
            if (changed) preferredWidthRatio = nextRatio;
            return changed;
        }
    }
}
