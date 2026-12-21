using UnityEngine;

namespace UdonWorks.AvatarPresetUploader
{
    internal sealed class ConfigureNameFieldFocus
    {
        string activeControlName;
        Rect activeControlRect;
        bool activeControlWasDrawn;

        internal void BeginEvent(Event current)
        {
            activeControlWasDrawn = false;
            if (current.type == EventType.MouseDown)
            {
                activeControlName = null;
            }
            else if (current.type == EventType.MouseUp)
            {
                if (!string.IsNullOrEmpty(activeControlName) && !activeControlRect.Contains(current.mousePosition))
                    activeControlName = null;
            }
            else if (current.type == EventType.KeyDown && current.keyCode == KeyCode.Tab)
            {
                activeControlName = null;
            }
        }

        internal void TrackField(string controlName, Rect rect, Event current)
        {
            if (current.type == EventType.MouseDown && rect.Contains(current.mousePosition))
                activeControlName = controlName;

            if (string.Equals(activeControlName, controlName, System.StringComparison.Ordinal))
            {
                activeControlRect = rect;
                activeControlWasDrawn = true;
            }
        }

        internal void Restore(System.Action<string> focusControl)
        {
            if (string.IsNullOrEmpty(activeControlName)) return;
            if (!activeControlWasDrawn)
            {
                activeControlName = null;
                return;
            }
            focusControl(activeControlName);
        }

        internal string ActiveControlName { get { return activeControlName; } }
    }
}
