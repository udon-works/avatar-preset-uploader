using System;
using UnityEditor;
using UnityEngine;

namespace UdonWorks.AvatarPresetUploader
{
    public struct CombinationLayoutMetrics
    {
        public float filterWidth;
        public float bodyHeight;
        public float pendingListHeight;
        public float regularListHeight;
        public float detailHeight;
    }

    public static class PrototypeLayout
    {
        public static Rect ReserveContentRect()
        {
            return GUILayoutUtility.GetRect(0f, 0f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
        }

        public static void DrawCombinationBody(Rect rect, Action drawFilters, Action drawCards)
        {
            GUILayout.BeginArea(rect);
            EditorGUILayout.BeginHorizontal();
            drawFilters();
            drawCards();
            EditorGUILayout.EndHorizontal();
            GUILayout.EndArea();
        }

        public static CombinationLayoutMetrics Combinations(float width, float height, bool filtersExpanded, bool hasDetail, bool pendingExpanded, int pendingCount)
        {
            float detail = hasDetail ? Mathf.Min(142, Mathf.Max(112, height * .23f)) : 0;
            float body = Mathf.Max(0, height - detail - 8);
            float filter = filtersExpanded ? Mathf.Clamp(width * .29f, 165, 260) : 32;
            float lists = Mathf.Max(0, body - 54 - (pendingCount > 0 ? 22 : 0));
            float pending = pendingCount > 0 && pendingExpanded ? lists * .5f : 0;
            return new CombinationLayoutMetrics
            {
                filterWidth = filter,
                bodyHeight = body,
                pendingListHeight = pending,
                regularListHeight = lists - pending,
                detailHeight = detail
            };
        }

        public static Rect PublishRows(float width, float height)
        {
            const float fixedHeaderHeight = 34;
            return new Rect(0, fixedHeaderHeight, width, Mathf.Max(0, height - fixedHeaderHeight));
        }

        public static float PublishListWidth(float width, bool showErrorDetails)
        {
            return showErrorDetails ? Mathf.Clamp(width - Mathf.Clamp(width * .38f, 250, 360), 360, width) : width;
        }

        public static Vector2Int VisiblePublishRows(float scrollY, float viewportHeight, int rowCount, float rowHeight = 42)
        {
            int first = Mathf.Clamp(Mathf.FloorToInt(scrollY / rowHeight), 0, rowCount);
            int last = Mathf.Clamp(Mathf.CeilToInt((scrollY + viewportHeight) / rowHeight), first, rowCount);
            return new Vector2Int(first, last);
        }
    }
}
