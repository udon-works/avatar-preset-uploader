using System;
using UnityEditor;
using UnityEngine;

namespace UdonWorks.AvatarPresetUploader
{
    public static class PrototypeLayout
    {
        static GUIStyle publishFrameToolbarStyle;
        static bool publishFrameToolbarStyleIsProSkin;

        public const float CombinationFilterDividerWidth = 6f;
        public const float PendingReviewPadding = 6f;
        public const float PendingReviewContentOffset = PendingReviewPadding * 2f;
        public const float PendingReviewRegularSeparation = 16f;

        public static float PendingReviewInnerWidth(float contentWidth)
        {
            return Mathf.Max(1f, contentWidth - PendingReviewContentOffset * 2f);
        }

        public static float PendingReviewPanelHeight(bool present, bool expanded, bool hasCards,
            float cardsHeight, bool showEmpty, float headerHeight, float emptyHeight)
        {
            if (!present) return 0f;
            float height = headerHeight + PendingReviewPadding * 2f;
            if (!expanded) return height;
            if (hasCards) return height + 4f + cardsHeight;
            if (showEmpty) return height + 4f + emptyHeight;
            return height;
        }

        public static float PendingReviewRegularTop(bool present, float panelHeight)
        {
            return present ? panelHeight + PendingReviewRegularSeparation : 0f;
        }

        public static void DrawCombinationBody(Action drawFilters, Action<Rect> drawDivider, Action drawCards)
        {
            EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            EditorGUILayout.BeginHorizontal(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            drawFilters();
            Rect dividerRect = GUILayoutUtility.GetRect(CombinationFilterDividerWidth, CombinationFilterDividerWidth,
                GUILayout.Width(CombinationFilterDividerWidth), GUILayout.ExpandHeight(true));
            drawDivider(dividerRect);
            drawCards();
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.EndVertical();
        }

        public static Vector2 DrawCombinationViewport(Vector2 scroll, float contentHeight,
            Action<Rect, Vector2> drawContents)
        {
            Rect viewport = GUILayoutUtility.GetRect(0f, 0f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            return DrawCombinationViewport(scroll, viewport, contentHeight, drawContents);
        }

        public static Vector2 DrawCombinationViewport(Vector2 scroll, Rect viewport, float contentHeight,
            Action<Rect, Vector2> drawContents)
        {
            float scrollbarGutter = ScrollbarGutter(GUI.skin.verticalScrollbar, 16f);
            return DrawCombinationViewport(scroll, viewport, contentHeight, scrollbarGutter, drawContents);
        }

        public static Vector2 DrawCombinationViewport(Vector2 scroll, Rect viewport, float contentHeight,
            float scrollbarGutter, Action<Rect, Vector2> drawContents)
        {
            float contentWidth = CombinationViewportContentWidth(viewport.width, scrollbarGutter);
            scroll = GUI.BeginScrollView(viewport, scroll,
                new Rect(0f, 0f, contentWidth, Mathf.Max(viewport.height, contentHeight)), false, false);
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

        public static Vector2Int VisibleGridRows(float scrollY, float viewportHeight, float[] rowHeights)
        {
            if (rowHeights == null || rowHeights.Length == 0) return Vector2Int.zero;
            float visibleTop = Mathf.Max(0f, scrollY);
            float visibleBottom = Mathf.Max(0f, scrollY + Mathf.Max(0f, viewportHeight));
            if (visibleBottom <= visibleTop) return Vector2Int.zero;
            float top = 0f;
            int first = 0;
            while (first < rowHeights.Length && top + rowHeights[first] <= visibleTop) top += rowHeights[first++];
            int last = first;
            float bottom = top;
            while (last < rowHeights.Length && bottom < visibleBottom) bottom += rowHeights[last++];
            return new Vector2Int(first, last);
        }

        public static float GridRowTop(float[] rowHeights, int row)
        {
            float top = 0f;
            for (int i = 0; i < Mathf.Min(row, rowHeights == null ? 0 : rowHeights.Length); i++) top += rowHeights[i];
            return top;
        }

        public static float GridRowsHeight(float[] rowHeights)
        {
            float height = 0f;
            if (rowHeights != null) foreach (float rowHeight in rowHeights) height += rowHeight;
            return height;
        }

        public static float[] GridRowHeights(float[] itemHeights, int columns, float spacing)
        {
            if (itemHeights == null || itemHeights.Length == 0) return Array.Empty<float>();
            columns = Mathf.Max(1, columns);
            var rows = new float[(itemHeights.Length + columns - 1) / columns];
            for (int row = 0; row < rows.Length; row++)
            {
                float tallest = 0f;
                for (int column = 0; column < columns && row * columns + column < itemHeights.Length; column++)
                    tallest = Mathf.Max(tallest, itemHeights[row * columns + column]);
                rows[row] = tallest + spacing;
            }
            return rows;
        }

        public static float CombinationNameHeight(string name, float width, float lineHeight,
            Func<string, float, float> measureWrappedHeight)
        {
            return Mathf.Max(lineHeight, measureWrappedHeight(name ?? string.Empty, Mathf.Max(1f, width)));
        }

        public static float CombinationRegularTop(bool hasPendingHeader, int pendingRows, bool showPendingEmpty,
            float headerHeight, float rowHeight, float emptyHeight)
        {
            if (!hasPendingHeader) return 0f;
            if (pendingRows > 0) return headerHeight + 4f + pendingRows * rowHeight + 10f;
            return showPendingEmpty ? headerHeight + emptyHeight + 10f : headerHeight + 8f;
        }

        public static float CombinationRegularTop(bool hasPendingHeader, float pendingRowsHeight,
            bool showPendingEmpty, float headerHeight, float emptyHeight)
        {
            if (!hasPendingHeader) return 0f;
            if (pendingRowsHeight > 0f) return headerHeight + 4f + pendingRowsHeight + 10f;
            return showPendingEmpty ? headerHeight + emptyHeight + 10f : headerHeight + 8f;
        }

        public static float CombinationFilterPanelWidth(float windowWidth, bool expanded,
            float preferredWidthRatio = .24f)
        {
            if (!expanded) return 32f;
            float ratio = preferredWidthRatio > 0f ? preferredWidthRatio : .24f;
            return ClampCombinationFilterPanelWidth(windowWidth, windowWidth * ratio);
        }

        public static float ClampCombinationFilterPanelWidth(float windowWidth, float preferredWidth)
        {
            const float minimumPaneWidth = 160f;
            const float minimumCardViewportWidth = 180f;
            const float horizontalChrome = 20f;
            float maximumPaneWidth = Mathf.Max(minimumPaneWidth,
                windowWidth - minimumCardViewportWidth - CombinationFilterDividerWidth - horizontalChrome);
            return Mathf.Clamp(preferredWidth, minimumPaneWidth, maximumPaneWidth);
        }

        public static float CombinationFilterContentWidth(float panelWidth, float panelPadding, float scrollbarWidth)
        {
            return Mathf.Max(1f, panelWidth - panelPadding - scrollbarWidth - 2f);
        }

        public static float CombinationViewportContentWidth(float viewportWidth, float scrollbarWidth)
        {
            return Mathf.Max(1f, viewportWidth - scrollbarWidth);
        }

        public static float ScrollbarGutter(GUIStyle scrollbarStyle, float minimumWidth)
        {
            if (scrollbarStyle == null) return minimumWidth;
            return Mathf.Max(minimumWidth, scrollbarStyle.fixedWidth + scrollbarStyle.margin.horizontal);
        }

        public static int GridColumnCount(float width, float minimumCardWidth, float maximumCardWidth, float spacing)
        {
            float available = Mathf.Max(0f, width);
            int maximumColumns = Mathf.Max(1, Mathf.FloorToInt((available + spacing) / (minimumCardWidth + spacing)));
            int compactColumns = Mathf.Max(1, Mathf.CeilToInt((available + spacing) / (maximumCardWidth + spacing)));
            return Mathf.Min(maximumColumns, compactColumns);
        }

        public static float GridCardWidth(float width, int columns, float spacing)
        {
            return Mathf.Max(0f, (width - Mathf.Max(0, columns - 1) * spacing) / Mathf.Max(1, columns));
        }

        public static float CombinationThumbnailHeight(float innerWidth, float textureAspectRatio)
        {
            return Mathf.Max(0f, innerWidth) / textureAspectRatio;
        }

        public static float CombinationInfoPopupHeight(float measuredHeadingHeight, float measuredWrappedContentHeight,
            float controlHeight, float verticalChrome, float minimumHeight, float maximumHeight)
        {
            return Mathf.Clamp(measuredHeadingHeight + measuredWrappedContentHeight + controlHeight + verticalChrome,
                minimumHeight, maximumHeight);
        }

        public static bool WrapCombinationHeader(float availableWidth, float summaryWidth, float actionsWidth)
        {
            return summaryWidth + actionsWidth + 16f > availableWidth;
        }

        public static bool ShowAdvancedCombinationMatching(CombinationFilterMode drawMode, bool hasMultipleAllowedGroups)
        {
            return drawMode == CombinationFilterMode.FilterByOptions && hasMultipleAllowedGroups;
        }

        public static string FitFilterLabel(string label, GUIStyle style, float width)
        {
            return FitFilterLabel(label, width, content => style.CalcSize(content).x);
        }

        public static string FitFilterLabel(string label, float width, Func<GUIContent, float> measureWidth)
        {
            if (measureWidth(new GUIContent(label)) <= width) return label;
            const string suffix = "...";
            int length = label.Length;
            while (length > 0 && measureWidth(new GUIContent(label.Substring(0, length) + suffix)) > width)
            {
                length--;
                if (length > 0 && char.IsHighSurrogate(label[length - 1])) length--;
            }
            return label.Substring(0, length) + suffix;
        }

        public static void DrawPublishFrame(Action drawHeader, Action drawTable, Action drawFooter)
        {
            EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            EditorGUILayout.BeginVertical(PublishFrameToolbarStyle(), GUILayout.ExpandWidth(true));
            drawHeader();
            EditorGUILayout.EndVertical();
            drawTable();
            EditorGUILayout.BeginVertical(PublishFrameToolbarStyle(), GUILayout.ExpandWidth(true));
            drawFooter();
            EditorGUILayout.EndVertical();
            EditorGUILayout.EndVertical();
        }

        static GUIStyle PublishFrameToolbarStyle()
        {
            bool isProSkin = EditorGUIUtility.isProSkin;
            if (publishFrameToolbarStyle == null || publishFrameToolbarStyleIsProSkin != isProSkin)
            {
                // Keep the toolbar skin and padding while allowing wrapped frame contents to determine height.
                publishFrameToolbarStyle = new GUIStyle(EditorStyles.toolbar)
                {
                    fixedHeight = 0f,
                    stretchHeight = false
                };
                publishFrameToolbarStyleIsProSkin = isProSkin;
            }
            return publishFrameToolbarStyle;
        }

        public static void DrawPublishViewport(Action<Rect> drawContents)
        {
            Rect viewport = GUILayoutUtility.GetRect(0f, 0f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            drawContents(viewport);
        }

        public static Rect PublishRows(float width, float height)
        {
            const float fixedHeaderHeight = 38;
            return new Rect(0, fixedHeaderHeight, width, Mathf.Max(0, height - fixedHeaderHeight));
        }

        public static float PublishNameColumnWidth(float contentWidth)
        {
            float maximum = Mathf.Min(270f, Mathf.Max(112f, contentWidth - 235f));
            return Mathf.Clamp(contentWidth * .34f, Mathf.Min(112f, maximum), maximum);
        }

        public static float PublishPlatformColumnWidth(float contentWidth, float nameWidth)
        {
            const float platformStartChrome = 58f;
            const float rightChrome = 3f;
            return Mathf.Max(32f, (contentWidth - nameWidth - platformStartChrome - rightChrome) / 3f);
        }

        public static float ClampPublishPopupX(float anchorX, float windowX, float windowWidth,
            float popupWidth, float margin = 8f)
        {
            float minimum = windowX + Mathf.Max(0f, margin);
            float maximum = windowX + Mathf.Max(0f, windowWidth - popupWidth - margin);
            return Mathf.Clamp(anchorX, minimum, Mathf.Max(minimum, maximum));
        }

        public static Vector2Int VisiblePublishRows(float scrollY, float viewportHeight, float[] rowHeights)
        {
            return VisibleGridRows(scrollY, viewportHeight, rowHeights);
        }

        public static float PublishRowTop(float[] rowHeights, int row) => GridRowTop(rowHeights, row);

        public static float PublishRowsHeight(float[] rowHeights) => GridRowsHeight(rowHeights);

        public static float[] PublishRowOffsets(float[] rowHeights)
        {
            int count = rowHeights == null ? 0 : rowHeights.Length;
            var offsets = new float[count + 1];
            for (int index = 0; index < count; index++) offsets[index + 1] = offsets[index] + Mathf.Max(0f, rowHeights[index]);
            return offsets;
        }

        public static float PublishOffsetHeight(float[] rowOffsets)
        {
            return rowOffsets == null || rowOffsets.Length == 0 ? 0f : rowOffsets[rowOffsets.Length - 1];
        }

        public static float PublishRowTopFromOffsets(float[] rowOffsets, int row)
        {
            if (rowOffsets == null || rowOffsets.Length <= 1) return 0f;
            return rowOffsets[Mathf.Clamp(row, 0, rowOffsets.Length - 1)];
        }

        public static Vector2Int VisiblePublishRowsFromOffsets(float scrollY, float viewportHeight, float[] rowOffsets)
        {
            if (rowOffsets == null || rowOffsets.Length <= 1) return Vector2Int.zero;
            int count = rowOffsets.Length - 1;
            float start = Mathf.Max(0f, scrollY);
            float end = start + Mathf.Max(0f, viewportHeight);
            int low = 0;
            int high = count;
            while (low < high)
            {
                int middle = low + (high - low) / 2;
                if (rowOffsets[middle + 1] <= start) low = middle + 1;
                else high = middle;
            }
            int first = low;
            low = 0;
            high = count;
            while (low < high)
            {
                int middle = low + (high - low) / 2;
                if (rowOffsets[middle] < end) low = middle + 1;
                else high = middle;
            }
            return new Vector2Int(first, Mathf.Max(first, low));
        }

        public static float PublishRowHeight(float wrappedNameHeight, float minimumHeight, float operationContentHeight)
        {
            return Mathf.Max(minimumHeight, Mathf.Max(wrappedNameHeight + 27f, operationContentHeight));
        }

        public static float ClampPublishPaneHeight(float preferredHeight, float availableHeight,
            float minimumHeight = 112f, float reservedMatrixHeight = 96f)
        {
            float available = Mathf.Max(0f, availableHeight);
            float maximum = Mathf.Clamp(available - Mathf.Max(0f, reservedMatrixHeight), 0f, available);
            float minimum = Mathf.Min(Mathf.Max(0f, minimumHeight), maximum);
            return Mathf.Clamp(preferredHeight, minimum, maximum);
        }
    }
}
