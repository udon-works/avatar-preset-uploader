using System;
using System.Collections.Generic;
using UnityEditor;

namespace UdonWorks.AvatarPresetUploader
{
    internal static class ConfigureEditorActions
    {
        internal static void Commit(AvatarPresetSettings settings, string label, Action change)
        {
            Undo.SetCurrentGroupName(label);
            Undo.RecordObject(settings, label);
            var historicalNames = CombinationEngine.CaptureHistoricalNames(settings);
            change();
            CombinationEngine.Reconcile(settings);
            CombinationEngine.RestoreHistoricalNames(settings, historicalNames);
            DemoPipeline.MarkConfigurationChanged(settings);
            EditorUtility.SetDirty(settings);
        }

        internal static bool Move<T>(List<T> items, int sourceIndex, int destinationIndex)
        {
            if (sourceIndex < 0 || sourceIndex >= items.Count || destinationIndex < 0 || destinationIndex >= items.Count || sourceIndex == destinationIndex)
                return false;
            var item = items[sourceIndex];
            items.RemoveAt(sourceIndex);
            items.Insert(destinationIndex, item);
            return true;
        }
    }
}
