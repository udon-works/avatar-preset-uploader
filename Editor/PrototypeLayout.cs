using System;
using UnityEditor;
using UnityEngine;

namespace UdonWorks.AvatarPresetUploader
{
    public static class PrototypeLayout
    {
        public static void DrawCombinationBody(Action drawFilters, Action drawCards)
        {
            EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            EditorGUILayout.BeginHorizontal(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            drawFilters();
            drawCards();
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();
        }

        public static Vector2 DrawCombinationViewport(Vector2 scroll, float contentHeight,
            Action<Rect, Vector2> drawContents)
        {
            Rect viewport = GUILayoutUtility.GetRect(0f, 0f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            scroll = GUI.BeginScrollView(viewport, scroll,
                new Rect(0f, 0f, Mathf.Max(0f, viewport.width - 16f), Mathf.Max(viewport.height, contentHeight)));
            drawContents(viewport, scroll);
            GUI.EndScrollView();
            return scroll;
        }

        public static Vector2Int VisibleGridRows(float scrollY, float viewportHeight, int rowCount, float rowHeight)
        {
            int first = Mathf.Clamp(Mathf.FloorToInt(scrollY / rowHeight), 0, rowCount);
            int last = Mathf.Clamp(Mathf.CeilToInt((scrollY + viewportHeight) / rowHeight), first, rowCount);
            return new Vector2Int(first, last);
        }

        public static int GridColumnCount(float width, float cardWidth, float spacing)
        {
            return Mathf.Max(1, Mathf.FloorToInt((Mathf.Max(0f, width) + spacing) / (cardWidth + spacing)));
        }

        public static float CombinationRegularTop(int pendingRows, bool showPendingEmpty, float rowHeight,
            float pendingEmptyHeight, float sectionGap)
        {
            if (pendingRows > 0) return pendingRows * rowHeight + sectionGap;
            return showPendingEmpty ? pendingEmptyHeight + sectionGap : 0f;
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
