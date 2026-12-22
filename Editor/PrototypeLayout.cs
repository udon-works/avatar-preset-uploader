using System;
using UnityEditor;
using UnityEngine;

namespace UdonWorks.AvatarPresetUploader
{
    public static class PrototypeLayout
    {
        public static void DrawCombinationBody(bool hasDetail,
            Action drawFilters, Action drawCards, Action drawDetail)
        {
            EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            EditorGUILayout.BeginHorizontal(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            drawFilters();
            drawCards();
            EditorGUILayout.EndHorizontal();
            if (hasDetail)
            {
                EditorGUILayout.BeginVertical(EditorStyles.helpBox, GUILayout.ExpandWidth(true), GUILayout.Height(142f));
                drawDetail();
                EditorGUILayout.EndVertical();
            }
            EditorGUILayout.EndVertical();
        }

        public static void DrawCombinationCards(int matchingCount, int pendingCount,
            ref bool pendingExpanded, ref bool includePending, Action drawPendingActions,
            Action drawBulkActions, Action<bool> drawPendingGrid, Action drawRegularGrid)
        {
            EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label(matchingCount + " matching combination(s)", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(pendingCount == 0)) drawPendingActions();
            drawBulkActions();
            EditorGUILayout.EndHorizontal();
            GUILayout.Label(pendingCount + " decision(s) pending. Recommendations are not confirmed.", EditorStyles.miniLabel);
            var pendingLabel = pendingCount > 0 ? new GUIContent("Pending Review (" + pendingCount + ")") : GUIContent.none;
            bool pendingWasExpanded = pendingExpanded;
            pendingExpanded = EditorGUILayout.Foldout(pendingWasExpanded, pendingLabel, true, EditorStyles.foldoutHeader);
            includePending = EditorGUILayout.ToggleLeft("Include pending in regular list", includePending);
            bool showPending = pendingCount > 0 && pendingWasExpanded;
            drawPendingGrid(showPending);
            drawRegularGrid();
            EditorGUILayout.EndVertical();
        }

        public static Vector2 DrawGridViewport(Vector2 scroll, bool visible, float contentHeight, Action<Rect, Vector2> drawContents)
        {
            Rect viewport = visible
                ? GUILayoutUtility.GetRect(0f, 0f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true))
                : GUILayoutUtility.GetRect(0f, 0f, GUILayout.ExpandWidth(true), GUILayout.Height(0f));
            scroll = GUI.BeginScrollView(viewport, scroll, new Rect(0f, 0f, Mathf.Max(0f, viewport.width - 16f), contentHeight));
            drawContents(viewport, scroll);
            GUI.EndScrollView();
            return scroll;
        }

        public static void DrawPublishFrame(float footerHeight, Action drawHeader, Action drawTable, Action drawFooter)
        {
            EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            EditorGUILayout.BeginVertical(EditorStyles.toolbar, GUILayout.ExpandWidth(true), GUILayout.Height(76f));
            drawHeader();
            EditorGUILayout.EndVertical();
            drawTable();
            EditorGUILayout.BeginVertical(EditorStyles.toolbar, GUILayout.ExpandWidth(true), GUILayout.Height(footerHeight));
            drawFooter();
            EditorGUILayout.EndVertical();
            EditorGUILayout.EndVertical();
        }

        public static void DrawPublishViewport(Action<Rect> drawContents)
        {
            Rect viewport = GUILayoutUtility.GetRect(0f, 0f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            drawContents(viewport);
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
