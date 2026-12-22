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

        public static void DrawCombinationCards(float availableHeight, int matchingCount, int pendingCount,
            ref bool pendingExpanded, ref bool includePending, Action drawPendingActions,
            Action drawBulkActions, Action<float, bool> drawPendingGrid, Action<float> drawRegularGrid)
        {
            EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.Height(availableHeight));
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label(matchingCount + " matching combination(s)", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(pendingCount == 0)) drawPendingActions();
            drawBulkActions();
            EditorGUILayout.EndHorizontal();
            GUILayout.Label(pendingCount + " decision(s) pending. Recommendations are not confirmed.", EditorStyles.miniLabel);
            var pendingFoldoutRect = GUILayoutUtility.GetRect(1f,
                pendingCount > 0 ? EditorGUIUtility.singleLineHeight : 0f, GUILayout.ExpandWidth(true));
            var pendingLabel = pendingCount > 0 ? new GUIContent("Pending Review (" + pendingCount + ")") : GUIContent.none;
            pendingExpanded = EditorGUI.Foldout(pendingFoldoutRect, pendingExpanded, pendingLabel, true, EditorStyles.foldoutHeader);
            includePending = EditorGUILayout.ToggleLeft("Include pending in regular list", includePending);
            float listsHeight = Mathf.Max(0f, availableHeight - 54f - (pendingCount > 0 ? 22f : 0f));
            float pendingHeight = pendingCount > 0 && pendingExpanded ? listsHeight * .5f : 0f;
            float regularHeight = listsHeight - pendingHeight;
            drawPendingGrid(pendingHeight, pendingHeight > 0f);
            drawRegularGrid(regularHeight);
            EditorGUILayout.EndVertical();
        }

        public static void DrawPublishFrame(Rect rect, float headerHeight, float footerHeight, Action drawHeader, Action<float> drawTable, Action drawFooter)
        {
            GUILayout.BeginArea(new Rect(rect.x, rect.y, rect.width, headerHeight), EditorStyles.toolbar);
            drawHeader();
            GUILayout.EndArea();
            float tableHeight = Mathf.Max(0f, rect.height - headerHeight - footerHeight);
            GUILayout.BeginArea(new Rect(rect.x, rect.y + headerHeight, rect.width, tableHeight));
            drawTable(tableHeight);
            GUILayout.EndArea();
            GUILayout.BeginArea(new Rect(rect.x, rect.y + rect.height - footerHeight, rect.width, footerHeight), EditorStyles.toolbar);
            drawFooter();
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
