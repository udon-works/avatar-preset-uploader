using UnityEditor;
using UnityEngine;

namespace UdonWorks.AvatarPresetUploader
{
    internal enum ObjectReferenceState
    {
        None,
        Valid,
        Missing,
        SessionOnly,
        LostSessionOnly
    }

    internal struct ObjectReferenceNotice
    {
        internal readonly ObjectReferenceState state;
        internal readonly string message;
        internal readonly MessageType messageType;
        internal readonly bool canClear;

        internal ObjectReferenceNotice(ObjectReferenceState state, string message, MessageType messageType, bool canClear)
        {
            this.state = state;
            this.message = message;
            this.messageType = messageType;
            this.canClear = canClear;
        }

        internal bool visible { get { return !string.IsNullOrEmpty(message); } }
    }

    internal static class ObjectReferencePresentation
    {
        internal static string FieldLabel(ObjectReferenceNotice notice, UnityEngine.Object displayedObject)
        {
            if (notice.state == ObjectReferenceState.Missing || notice.state == ObjectReferenceState.LostSessionOnly)
                return "Missing";
            return displayedObject == null ? "None" : displayedObject.name;
        }

        internal static Rect MissingLabelRect(Rect objectFieldRect)
        {
            const float pickerWidth = 18f;
            return new Rect(objectFieldRect.x, objectFieldRect.y,
                Mathf.Max(1f, objectFieldRect.width - pickerWidth), objectFieldRect.height);
        }

        internal static ObjectReferenceNotice Source(AvatarPresetSettings settings)
        {
            if (settings.HasTransientAvatarRoot)
            {
                if (settings.HasLostTransientAvatarRoot)
                {
                    string message = string.IsNullOrEmpty(settings.avatarRootId)
                        ? "The session-only source object is no longer available. Reassign it or clear the field."
                        : AvatarPresetSettings.Resolve(settings.avatarRootId) != null
                            ? "The session-only source object is gone; the previous saved source is shown again. Reassign it or clear the field."
                            : "The session-only source object and its previous saved source are missing. Select another avatar or clear the field.";
                    return Warning(ObjectReferenceState.LostSessionOnly, message, true);
                }
                return Info(ObjectReferenceState.SessionOnly,
                    "Session only until the scene is saved. A domain reload before saving clears this selection.");
            }

            if (string.IsNullOrEmpty(settings.avatarRootId)) return None();
            if (settings.AvatarRoot != null) return Valid();
            return Warning(ObjectReferenceState.Missing,
                "The source avatar is missing. Select another avatar or clear the field.", true);
        }

        internal static ObjectReferenceNotice Target(AvatarPresetSettings settings, PresetOption option, int index)
        {
            if (settings.HasTransientOptionTarget(option, index))
            {
                if (settings.HasLostTransientOptionTarget(option, index))
                {
                    string savedId = option.targetIds[index];
                    string message = string.IsNullOrEmpty(savedId)
                        ? "The session-only target object is no longer available. Reassign it or clear the field."
                        : AvatarPresetSettings.Resolve(savedId) != null
                            ? "The session-only target is gone; the previous saved target is shown again. Reassign it or clear the field."
                            : "The session-only target and its previous saved target are missing. Select another object or clear the field.";
                    return Warning(ObjectReferenceState.LostSessionOnly, message, true);
                }
                return Info(ObjectReferenceState.SessionOnly,
                    "Session only until the scene is saved. A domain reload before saving clears this selection.");
            }

            if (string.IsNullOrEmpty(option.targetIds[index])) return None();
            if (settings.GetOptionTarget(option, index) != null) return Valid();
            return Warning(ObjectReferenceState.Missing,
                "The target object is missing. Select another object or clear the field.", true);
        }

        internal static float HelpBoxHeight(ObjectReferenceNotice notice, float width)
        {
            return HelpBoxHeight(notice, width, EditorStyles.helpBox);
        }

        internal static float HelpBoxHeight(ObjectReferenceNotice notice, float width, GUIStyle style)
        {
            return notice.visible
                ? style.CalcHeight(new GUIContent(notice.message), Mathf.Max(1f, width))
                : 0f;
        }

        private static ObjectReferenceNotice None() { return new ObjectReferenceNotice(ObjectReferenceState.None, "", MessageType.None, false); }
        private static ObjectReferenceNotice Valid() { return new ObjectReferenceNotice(ObjectReferenceState.Valid, "", MessageType.None, false); }
        private static ObjectReferenceNotice Info(ObjectReferenceState state, string message)
        {
            return new ObjectReferenceNotice(state, message, MessageType.Info, false);
        }
        private static ObjectReferenceNotice Warning(ObjectReferenceState state, string message, bool canClear)
        {
            return new ObjectReferenceNotice(state, message, MessageType.Warning, canClear);
        }
    }
}
