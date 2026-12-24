using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace UdonWorks.AvatarPresetUploader
{
    internal sealed class PublishMatrixTreeView : TreeView
    {
        internal const int AvatarColumn = 0;
        internal const int FirstPlatformColumn = 1;
        internal const int MergedPlatformsColumn = -1;

        readonly Func<PublishMatrixRow, float, float> measureRow;
        readonly Action<PublishMatrixRow, int, Rect, Rect> drawCell;
        readonly Action manualScroll;
        readonly Action requestRepaint;
        readonly Dictionary<string, int> itemIds = new Dictionary<string, int>(StringComparer.Ordinal);
        List<PublishMatrixRow> rows = new List<PublishMatrixRow>();
        bool selectionVisible;
        float lastRenderWidth = -1f;
        float lastAvatarColumnWidth = -1f;

        internal MultiColumnHeader Header => multiColumnHeader;
        internal int RowCount => rows.Count;
        internal bool ColumnReorderingEnabled => ((PublishMatrixHeader)multiColumnHeader).ColumnReorderingEnabled;

        internal PublishMatrixTreeView(TreeViewState state,
            Func<int, PublishSelectionAggregate> getHeaderSelection,
            Func<int, bool> hasHeaderTargets,
            Action<int, bool> setHeaderSelection,
            Func<PublishMatrixRow, float, float> measureRow,
            Action<PublishMatrixRow, int, Rect, Rect> drawCell,
            Action manualScroll,
            Action requestRepaint)
            : base(state, CreateHeader(getHeaderSelection, hasHeaderTargets, setHeaderSelection))
        {
            this.measureRow = measureRow;
            this.drawCell = drawCell;
            this.manualScroll = manualScroll;
            this.requestRepaint = requestRepaint;
            rowHeight = EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing * 2f;
            cellMargin = 0f;
            showAlternatingRowBackgrounds = true;
            showBorder = true;
            Reload();
        }

        static PublishMatrixHeader CreateHeader(Func<int, PublishSelectionAggregate> getHeaderSelection,
            Func<int, bool> hasHeaderTargets, Action<int, bool> setHeaderSelection)
        {
            var columns = new[]
            {
                CreateColumn("Avatar", 190f, 142f, 420f),
                CreateColumn("Windows", 132f, 112f, 260f),
                CreateColumn("Android", 132f, 112f, 260f),
                CreateColumn("iOS", 132f, 112f, 260f)
            };
            var header = new PublishMatrixHeader(new MultiColumnHeaderState(columns),
                getHeaderSelection, hasHeaderTargets, setHeaderSelection);
            header.canSort = false;
            return header;
        }

        static MultiColumnHeaderState.Column CreateColumn(string label, float width, float minWidth, float maxWidth)
        {
            return new MultiColumnHeaderState.Column
            {
                headerContent = new GUIContent(label),
                headerTextAlignment = TextAlignment.Left,
                width = width,
                minWidth = minWidth,
                maxWidth = maxWidth,
                autoResize = true,
                allowToggleVisibility = false,
                canSort = false
            };
        }

        internal void SetRows(List<PublishMatrixRow> nextRows, bool canSelect)
        {
            nextRows = nextRows ?? new List<PublishMatrixRow>();
            bool identityChanged = nextRows.Count != rows.Count;
            if (!identityChanged)
                for (int index = 0; index < nextRows.Count; index++)
                    if (!string.Equals(rows[index].key, nextRows[index].key, StringComparison.Ordinal))
                    {
                        identityChanged = true;
                        break;
                    }

            bool layoutChanged = selectionVisible != canSelect;
            if (!identityChanged && isInitialized)
            {
                IList<TreeViewItem> currentItems = GetRows();
                if (currentItems == null || currentItems.Count != nextRows.Count)
                    identityChanged = true;
                for (int index = 0; !identityChanged && index < nextRows.Count; index++)
                {
                    var item = (PublishMatrixItem)currentItems[index];
                    float nextHeight = measureRow(nextRows[index], Mathf.Max(1f,
                        multiColumnHeader.state.columns[AvatarColumn].width));
                    if (Mathf.Abs(item.measuredHeight - nextHeight) > .5f) layoutChanged = true;
                    item.row = nextRows[index];
                    item.measuredHeight = nextHeight;
                }
            }

            rows = nextRows;
            selectionVisible = canSelect;
            ((PublishMatrixHeader)multiColumnHeader).SetSelectionVisible(selectionVisible, rows.Count > 0);

            if (identityChanged) Reload();
            else if (layoutChanged) RefreshCustomRowHeights();
        }

        protected override TreeViewItem BuildRoot()
        {
            var root = new TreeViewItem { id = 0, depth = -1, displayName = "Root" };
            root.children = new List<TreeViewItem>(rows.Count);
            foreach (var row in rows)
            {
                if (!itemIds.TryGetValue(row.key, out int id))
                {
                    id = itemIds.Count + 1;
                    itemIds[row.key] = id;
                }
                float height = measureRow(row, Mathf.Max(1f, multiColumnHeader.state.columns[AvatarColumn].width));
                root.children.Add(new PublishMatrixItem(id, row, height));
            }
            SetupDepthsFromParentsAndChildren(root);
            return root;
        }

        protected override float GetCustomRowHeight(int row, TreeViewItem item)
        {
            return Mathf.Max(rowHeight, measureRow(((PublishMatrixItem)item).row,
                Mathf.Max(1f, multiColumnHeader.state.columns[AvatarColumn].width)));
        }

        protected override void RowGUI(RowGUIArgs args)
        {
            var item = (PublishMatrixItem)args.item;
            Event current = Event.current;
            if (current.type == EventType.MouseDown && current.button == 0 && args.rowRect.Contains(current.mousePosition))
            {
                SelectionClick(item, false);
                SetFocus();
            }

            var cellRects = new Rect[4];
            var visible = new bool[4];
            for (int visibleIndex = 0; visibleIndex < args.GetNumVisibleColumns(); visibleIndex++)
            {
                int column = args.GetColumn(visibleIndex);
                if (column < 0 || column >= cellRects.Length) continue;
                cellRects[column] = args.GetCellRect(visibleIndex);
                visible[column] = true;
            }

            if (visible[AvatarColumn]) drawCell(item.row, AvatarColumn, cellRects[AvatarColumn], args.rowRect);
            if (item.row.isDeletion)
            {
                if (visible[1] && visible[2] && visible[3])
                    drawCell(item.row, MergedPlatformsColumn,
                        Union(Union(cellRects[1], cellRects[2]), cellRects[3]), args.rowRect);
                return;
            }
            for (int column = FirstPlatformColumn; column < cellRects.Length; column++)
                if (visible[column]) drawCell(item.row, column, cellRects[column], args.rowRect);
        }

        static Rect Union(Rect first, Rect second)
        {
            float x = Mathf.Min(first.xMin, second.xMin);
            float y = Mathf.Min(first.yMin, second.yMin);
            float xMax = Mathf.Max(first.xMax, second.xMax);
            float yMax = Mathf.Max(first.yMax, second.yMax);
            return Rect.MinMaxRect(x, y, xMax, yMax);
        }

        protected override bool CanMultiSelect(TreeViewItem item) => false;
        protected override bool CanRename(TreeViewItem item) => false;
        protected override void RenameEnded(RenameEndedArgs args) { }

        internal void Draw(Rect rect)
        {
            if (Event.current.type == EventType.ScrollWheel && rect.Contains(Event.current.mousePosition))
                manualScroll?.Invoke();
            else if ((Event.current.type == EventType.MouseDown || Event.current.type == EventType.MouseDrag) &&
                rect.Contains(Event.current.mousePosition) && Event.current.mousePosition.x >= rect.xMax - 18f)
                manualScroll?.Invoke();
            base.OnGUI(rect);
            if (Mathf.Abs(lastRenderWidth - rect.width) > .5f)
            {
                lastRenderWidth = rect.width;
                multiColumnHeader.ResizeToFit();
                requestRepaint?.Invoke();
            }
            float avatarWidth = multiColumnHeader.state.columns[AvatarColumn].width;
            if (Mathf.Abs(lastAvatarColumnWidth - avatarWidth) > .5f)
            {
                lastAvatarColumnWidth = avatarWidth;
                if (isInitialized)
                {
                    foreach (var treeItem in GetRows())
                        if (treeItem is PublishMatrixItem item)
                            item.measuredHeight = measureRow(item.row, Mathf.Max(1f, avatarWidth));
                    RefreshCustomRowHeights();
                }
            }
        }

        internal int ItemIdForKey(string key)
        {
            return key != null && itemIds.TryGetValue(key, out int id) ? id : -1;
        }

        internal bool FrameKeyIfNotVisible(string key)
        {
            int id = ItemIdForKey(key);
            if (id < 0) return false;
            TreeViewItem item = FindItem(id, rootItem);
            if (item == null) return false;
            int row = FindRowOfItem(item);
            GetFirstAndLastVisibleRows(out int first, out int last);
            if (first < 0 || row < first || row > last) FrameItem(id);
            return true;
        }

        internal void SelectAndFrameKey(string key)
        {
            int id = ItemIdForKey(key);
            if (id < 0) return;
            SetSelection(new[] { id }, TreeViewSelectionOptions.RevealAndFrame);
            SetFocus();
        }

        internal bool IsKeySelected(string key)
        {
            int id = ItemIdForKey(key);
            if (id < 0) return false;
            foreach (int selected in GetSelection())
                if (selected == id) return true;
            return false;
        }

        internal Rect HeaderColumnRect(int column) => multiColumnHeader.GetColumnRect(column);

        internal void GetVisibleRowRange(out int first, out int last) => GetFirstAndLastVisibleRows(out first, out last);

        sealed class PublishMatrixItem : TreeViewItem
        {
            internal PublishMatrixRow row;
            internal float measuredHeight;

            internal PublishMatrixItem(int id, PublishMatrixRow row, float measuredHeight)
                : base(id, 0, row.name ?? "(unnamed)")
            {
                this.row = row;
                this.measuredHeight = measuredHeight;
            }
        }

        sealed class PublishMatrixHeader : MultiColumnHeader
        {
            readonly Func<int, PublishSelectionAggregate> getSelection;
            readonly Func<int, bool> hasTargets;
            readonly Action<int, bool> setSelection;
            bool selectionVisible;
            bool hasRows;
            internal bool ColumnReorderingEnabled => allowDraggingColumnsToReorder;

            internal PublishMatrixHeader(MultiColumnHeaderState state,
                Func<int, PublishSelectionAggregate> getSelection,
                Func<int, bool> hasTargets,
                Action<int, bool> setSelection) : base(state)
            {
                allowDraggingColumnsToReorder = false;
                this.getSelection = getSelection;
                this.hasTargets = hasTargets;
                this.setSelection = setSelection;
            }

            internal void SetSelectionVisible(bool visible, bool rowsExist)
            {
                selectionVisible = visible;
                hasRows = rowsExist;
            }

            protected override void ColumnHeaderGUI(MultiColumnHeaderState.Column column, Rect headerRect, int columnIndex)
            {
                if (selectionVisible && hasRows && hasTargets(columnIndex))
                {
                    PublishSelectionAggregate aggregate = getSelection(columnIndex);
                    float size = Mathf.Min(16f, headerRect.height - 4f);
                    Rect toggleRect = new Rect(headerRect.x + 4f,
                        headerRect.y + (headerRect.height - size) * .5f, size, size);
                    bool previousMixedValue = EditorGUI.showMixedValue;
                    bool next;
                    try
                    {
                        EditorGUI.showMixedValue = aggregate.mixed;
                        next = EditorGUI.Toggle(toggleRect,
                            new GUIContent("", "Select or clear " + column.headerContent.text), aggregate.all);
                    }
                    finally { EditorGUI.showMixedValue = previousMixedValue; }
                    if (next != aggregate.all) setSelection(columnIndex, next);
                    headerRect.xMin = toggleRect.xMax + 3f;
                }
                base.ColumnHeaderGUI(column, headerRect, columnIndex);
            }

            protected override void AddColumnHeaderContextMenuItems(GenericMenu menu) { }
        }
    }
}
