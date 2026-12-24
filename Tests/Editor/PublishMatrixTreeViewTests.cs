using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;
using UnityEngine.TestTools;

namespace UdonWorks.AvatarPresetUploader.Tests
{
    internal sealed class PublishMatrixTreeViewEventWindow : EditorWindow
    {
        internal PublishMatrixTreeView tree;
        internal List<PublishMatrixRow> rows;
        internal Rect treeRect;
        internal readonly Dictionary<int, Rect> headerRects = new Dictionary<int, Rect>();
        internal readonly Dictionary<string, Rect> cellRects = new Dictionary<string, Rect>();
        internal readonly Dictionary<string, Rect> rowRects = new Dictionary<string, Rect>();
        internal readonly Dictionary<string, Rect> toggleRects = new Dictionary<string, Rect>();
        internal Rect mergedDeletionRect;

        internal void Initialize(List<PublishMatrixRow> values)
        {
            rows = values;
            tree = new PublishMatrixTreeView(new TreeViewState(), _ => new PublishSelectionAggregate(false, false, false),
                _ => true, (_, __) => { }, MeasureRow, DrawCell, null, Repaint);
        }

        void OnGUI()
        {
            if (tree == null) return;
            headerRects.Clear();
            cellRects.Clear();
            rowRects.Clear();
            toggleRects.Clear();
            mergedDeletionRect = Rect.zero;
            treeRect = new Rect(0f, 0f, position.width, position.height);
            tree.SetRows(rows, true);
            tree.Draw(treeRect);
            for (int column = 0; column < 4; column++) headerRects[column] = tree.HeaderColumnRect(column);
        }

        static float MeasureRow(PublishMatrixRow row, float avatarWidth)
        {
            float textWidth = Mathf.Max(40f, avatarWidth - 30f);
            return Mathf.Max(EditorGUIUtility.singleLineHeight + 8f,
                EditorStyles.wordWrappedLabel.CalcHeight(new GUIContent(row.name), textWidth) + 8f);
        }

        void DrawCell(PublishMatrixRow row, int column, Rect cell, Rect rowRect)
        {
            rowRects[row.key] = rowRect;
            if (column == PublishMatrixTreeView.AvatarColumn)
            {
                GUI.Label(new Rect(cell.x + 4f, cell.y + 3f, Mathf.Max(20f, cell.width - 30f), cell.height - 6f),
                    row.name, EditorStyles.wordWrappedLabel);
                return;
            }
            if (row.isDeletion)
            {
                if (column == PublishMatrixTreeView.MergedPlatformsColumn) mergedDeletionRect = cell;
                return;
            }

            cellRects[row.key + ":" + column] = cell;
            int index = column - PublishMatrixTreeView.FirstPlatformColumn;
            Rect toggle = new Rect(cell.x + 4f, cell.y + 3f, 18f, EditorGUIUtility.singleLineHeight);
            toggleRects[row.key + ":" + column] = toggle;
            bool selected = EditorGUI.Toggle(toggle, row.platforms[index].selected);
            row.platforms[index].selected = selected;
        }
    }

    public sealed class PublishMatrixTreeViewTests
    {
        [UnityTest]
        public IEnumerator NativeColumnsAlignWithCellsAndWrapNamesAtSupportedWidths()
        {
            float[] widths = { 620f, 750f, 1200f };
            foreach (float width in widths)
            {
                PublishMatrixTreeViewEventWindow window = CreateWindow(width, 440f, CreateLayoutRows());
                try
                {
                    yield return null;
                    yield return null;
                    window.Repaint();
                    yield return null;

                    Assert.That(window.tree.ColumnReorderingEnabled, Is.False,
                        "The native header must keep the fixed platform column order.");
                    Assert.That(window.tree.Header.canSort, Is.False,
                        "The matrix header does not sort the platform columns.");
                    Assert.That(window.headerRects.Count, Is.EqualTo(4));
                    for (int column = 0; column < 4; column++)
                    {
                        Rect header = window.headerRects[column];
                        Assert.That(header.xMin, Is.GreaterThanOrEqualTo(-1f), "Header column begins inside the TreeView.");
                        Assert.That(header.xMax, Is.LessThanOrEqualTo(window.treeRect.width + 1f),
                            "Every native column fits without horizontal clipping at " + width + " pixels.");
                    }
                    foreach (int column in new[] { 1, 2, 3 })
                    {
                        Rect header = window.headerRects[column];
                        Rect cell = window.cellRects["short:" + column];
                        Assert.That(cell.xMin, Is.EqualTo(header.xMin).Within(1f), "Header and body use the same native column x.");
                        Assert.That(cell.width, Is.EqualTo(header.width).Within(1f), "Header and body use the same native column width.");
                    }

                    Assert.That(window.rowRects["long"].height, Is.GreaterThan(window.rowRects["short"].height),
                        "TreeView row height grows to fit the wrapped avatar name.");
                    Rect deletionMerged = window.mergedDeletionRect;
                    Rect firstPlatform = window.cellRects["short:1"];
                    Rect lastPlatform = window.cellRects["short:3"];
                    Assert.That(deletionMerged.xMin, Is.EqualTo(firstPlatform.xMin).Within(1f));
                    Assert.That(deletionMerged.xMax, Is.EqualTo(lastPlatform.xMax).Within(1f),
                        "Deletion status uses the union of the three platform cell rects.");
                }
                finally { CloseWindow(window); }
            }
        }

        [UnityTest]
        public IEnumerator NativeToggleReceivesClicksAndTreeViewFramesOffscreenRows()
        {
            var rows = new List<PublishMatrixRow>();
            for (int index = 0; index < 60; index++) rows.Add(CreateUploadRow("row-" + index, "Avatar " + index));
            PublishMatrixTreeViewEventWindow window = CreateWindow(620f, 300f, rows);
            try
            {
                yield return null;
                yield return null;
                Rect toggle = window.toggleRects["row-0:1"];
                yield return SendTreeContentMouse(window, EventType.MouseDown, toggle.center);
                yield return SendTreeContentMouse(window, EventType.MouseUp, toggle.center);
                yield return null;
                Assert.That(rows[0].platforms[0].selected, Is.True,
                    "TreeView row selection must leave the native cell toggle click actionable.");
                Assert.That(window.tree.IsKeySelected("row-0"), Is.True,
                    "Clicking a native cell toggle also selects its TreeView row.");

                window.tree.SelectAndFrameKey("row-0");
                Assert.That(window.tree.IsKeySelected("row-0"), Is.True,
                    "Native TreeView selection provides keyboard and focus ownership for a row.");
                Assert.That(window.tree.FrameKeyIfNotVisible("missing-row"), Is.False,
                    "Framing an unknown matrix key must be a no-op.");
                window.tree.FrameKeyIfNotVisible("row-59");
                window.Repaint();
                yield return null;
                yield return null;
                window.tree.GetVisibleRowRange(out int first, out int last);
                Assert.That(first, Is.LessThanOrEqualTo(59));
                Assert.That(last, Is.GreaterThanOrEqualTo(59), "Follow/error framing uses TreeView's visible row range.");
                Assert.That(last - first, Is.LessThan(rows.Count), "TreeView virtualizes the long list.");
            }
            finally { CloseWindow(window); }
        }

        [UnityTest]
        public IEnumerator NativeTreeViewMovesRowFocusWithKeyboardAfterRowClick()
        {
            var rows = new List<PublishMatrixRow>
            {
                CreateUploadRow("focus-0", "First avatar"),
                CreateUploadRow("focus-1", "Second avatar"),
                CreateUploadRow("focus-2", "Third avatar")
            };
            PublishMatrixTreeViewEventWindow window = CreateWindow(750f, 440f, rows);
            try
            {
                yield return null;
                yield return null;
                Rect firstRow = window.rowRects["focus-0"];
                Vector2 namePoint = new Vector2(window.headerRects[0].xMin + 72f, firstRow.center.y);
                yield return SendTreeContentMouse(window, EventType.MouseDown, namePoint);
                yield return SendTreeContentMouse(window, EventType.MouseUp, namePoint);
                Assert.That(window.tree.IsKeySelected("focus-0"), Is.True,
                    "A pointer click selects the TreeView row before keyboard navigation.");
                window.SendEvent(new Event { type = EventType.KeyDown, keyCode = KeyCode.DownArrow });
                yield return null;
                Assert.That(window.tree.IsKeySelected("focus-1"), Is.True,
                    "A focused native row responds to the Down Arrow after pointer selection.");
            }
            finally { CloseWindow(window); }
        }

        static PublishMatrixTreeViewEventWindow CreateWindow(float width, float height, List<PublishMatrixRow> rows)
        {
            var window = ScriptableObject.CreateInstance<PublishMatrixTreeViewEventWindow>();
            window.Initialize(rows);
            window.position = new Rect(100f, 100f, width, height);
            window.ShowUtility();
            window.Focus();
            window.position = new Rect(100f, 100f, width, height);
            return window;
        }

        static List<PublishMatrixRow> CreateLayoutRows()
        {
            var rows = new List<PublishMatrixRow>
            {
                CreateUploadRow("short", "Avatar"),
                CreateUploadRow("long", "A deliberately very long avatar display name that wraps across several lines to validate the variable native TreeView row height at all supported window widths"),
                new PublishMatrixRow
                {
                    key = "deletion",
                    combinationId = "removed",
                    blueprintId = "blueprint-removed",
                    name = "Removed avatar",
                    deletion = new DeletionRecord(),
                    platforms = new PlatformRecord[3]
                }
            };
            return rows;
        }

        static PublishMatrixRow CreateUploadRow(string key, string name)
        {
            var platforms = new PlatformRecord[3];
            for (int index = 0; index < platforms.Length; index++)
                platforms[index] = new PlatformRecord { combinationId = key, platform = (UploadPlatform)index };
            return new PublishMatrixRow
            {
                key = key,
                combinationId = key,
                blueprintId = "blueprint-" + key,
                name = name,
                platforms = platforms
            };
        }

        static IEnumerator SendTreeContentMouse(PublishMatrixTreeViewEventWindow window, EventType type, Vector2 point)
        {
            float headerHeight = window.headerRects[0].yMax;
            window.SendEvent(new Event { type = type, mousePosition = point + Vector2.up * headerHeight, button = 0 });
            yield return null;
        }

        static void CloseWindow(EditorWindow window)
        {
            if (!window) return;
            window.Close();
            Object.DestroyImmediate(window);
        }
    }
}
