using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.IMGUI.Controls;
using UnityEngine;

namespace UdonWorks.AvatarPresetUploader
{
    public sealed partial class AvatarPresetUploaderWindow
    {
        const float PublishPaneDividerHeight = 6f;
        bool draggingPublishErrorPane;
        bool publishErrorNeedsScroll;
        bool showRawLog;
        bool followActiveRows = true;
        Vector2 errorDetailScroll;
        TreeViewState publishTreeState = new TreeViewState();
        PublishMatrixTreeView publishTree;
        List<PublishMatrixRow> activePublishRows = new List<PublishMatrixRow>();
        Rect activePublishMatrixRect;
        Vector2 publishGuiScreenOrigin;
        internal Rect PublishTableRectForTests { get; private set; }
        internal Rect PublishMatrixRectForTests { get; private set; }
        internal Rect PublishErrorDividerRectForTests { get; private set; }
        internal Rect PublishErrorPaneRectForTests { get; private set; }
        internal Rect PublishErrorCountRectForTests { get; private set; }
        internal Rect PublishErrorPreviousRectForTests { get; private set; }
        internal Rect PublishErrorNextRectForTests { get; private set; }
        internal Rect PublishErrorCloseRectForTests { get; private set; }
        internal Rect PublishErrorScrollRectForTests { get; private set; }
        internal Rect PublishErrorTitleRectForTests { get; private set; }
        internal Rect PublishErrorStageRectForTests { get; private set; }
        internal Rect PublishErrorMessageRectForTests { get; private set; }
        internal Rect PublishErrorTargetRectForTests { get; private set; }
        internal Rect PublishErrorRawFoldoutRectForTests { get; private set; }
        internal Rect PublishErrorRawLogRectForTests { get; private set; }
        internal Rect PublishErrorCopyRectForTests { get; private set; }
        internal string PublishSharedFailureMessageForTests { get; private set; }
        internal Rect PublishErrorRetryRectForTests { get; private set; }
        internal Rect PublishSynchronizeRectForTests { get; private set; }
        internal string PublishErrorRenderedTextForTests { get; private set; }
        internal readonly List<(string rowKey, UploadPlatform? platform, Rect rect)> PublishFailureButtonRectsForTests =
            new List<(string rowKey, UploadPlatform? platform, Rect rect)>();

        void DrawPublish()
        {
            bool running = DemoPipeline.HasWork(settings);
            if (running && !settings.showRunResults)
            {
                settings.showRunResults = true;
                EditorUtility.SetDirty(settings);
                ScheduleSave();
            }
            List<PublishMatrixRow> rows = settings.showRunResults
                ? PublishMatrixProjection.BuildRunRows(settings)
                : PublishMatrixProjection.BuildSelectionRows(settings);
            if (settings.showRunResults && (settings.runRowKeys == null || settings.runRowKeys.Count == 0) && rows.Count > 0)
            {
                settings.runRowKeys = rows.Select(row => row.key).ToList();
                EditorUtility.SetDirty(settings);
                ScheduleSave();
            }
            int pending = settings.combinations.Count(x => x.wasPresent && x.decision == CombinationDecision.Pending);
            int uploadCount = settings.showRunResults ? settings.runPlatformKeys.Count : PublishMatrixProjection.SelectedUploadCount(rows);
            int deletionCount = settings.showRunResults ? settings.runDeletionKeys.Count : PublishMatrixProjection.SelectedDeletionCount(rows);
            int operationCount = uploadCount + deletionCount;
            int avatarCount = settings.showRunResults
                ? rows.Count(row => PublishMatrixProjection.IsParticipant(settings, row))
                : PublishMatrixProjection.SelectedAvatarCount(rows);

            PrototypeLayout.DrawPublishFrame(
                () => DrawPublishHeader(pending, avatarCount, uploadCount, deletionCount),
                () => DrawPublishTable(rows),
                () => DrawPublishFooter(operationCount));
        }

        void DrawPublishHeader(int pending, int avatars, int uploads, int deletions)
        {
            PublishSharedFailureMessageForTests = "";
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label("Build & Publish · SIMULATION", EditorStyles.boldLabel, GUILayout.ExpandWidth(false));
            GUILayout.FlexibleSpace();
            GUILayout.Label("Avatars " + avatars + "  |  Uploads " + uploads + "  |  Deletions " + deletions,
                EditorStyles.wordWrappedMiniLabel, GUILayout.ExpandWidth(true));
            EditorGUILayout.EndHorizontal();
            if (settings.showRunResults)
            {
                var counts = PublishMatrixProjection.GetRunSummary(settings);
                bool active = DemoPipeline.HasWork(settings);
                EditorGUILayout.BeginHorizontal();
                GUILayout.Label(PublishRunState(counts, active, settings.sharedFailurePaused), EditorStyles.boldLabel,
                    GUILayout.ExpandWidth(false));
                Rect progressRect = GUILayoutUtility.GetRect(0f, 14f, GUILayout.ExpandWidth(true));
                float progress = counts.total == 0 ? 0f : Mathf.Clamp01((float)counts.processed / counts.total);
                EditorGUI.ProgressBar(progressRect, progress, counts.processed + " / " + counts.total + " processed");
                EditorGUILayout.EndHorizontal();
                if (settings.sharedFailurePaused && !string.IsNullOrEmpty(settings.sharedFailureMessage))
                {
                    PublishSharedFailureMessageForTests = settings.sharedFailureMessage;
                    EditorGUILayout.HelpBox(settings.sharedFailureMessage, MessageType.Warning, true);
                }
                GUILayout.Label("Succeeded " + counts.succeeded + "  |  Running " + counts.running +
                    "  |  Failed " + counts.failed + "  |  Queued " + counts.queued +
                    "  |  Canceled " + counts.canceled, EditorStyles.wordWrappedMiniLabel);
                if (active)
                {
                    string current = CurrentPublishOperation(out float currentProgress, out bool hasProgress);
                    if (!string.IsNullOrEmpty(current))
                    {
                        EditorGUILayout.BeginHorizontal();
                        GUILayout.Label("Current: " + current, EditorStyles.wordWrappedMiniLabel, GUILayout.ExpandWidth(true));
                        if (hasProgress) GUILayout.Label(Mathf.RoundToInt(currentProgress * 100f) + "%", EditorStyles.miniLabel, GUILayout.Width(38f));
                        EditorGUILayout.EndHorizontal();
                    }
                }
            }
            else if (pending > 0)
            {
                GUILayout.Label("Choose eligible platform uploads and avatar-wide deletions below.", EditorStyles.wordWrappedMiniLabel);
            }
            else
            {
                GUILayout.Label("Choose eligible platform uploads and avatar-wide deletions below.", EditorStyles.wordWrappedMiniLabel);
            }
            if (pending > 0) DrawPendingPublishWarning(pending);
        }

        void DrawPendingPublishWarning(int pending)
        {
            EditorGUILayout.BeginHorizontal();
            EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true));
            EditorGUILayout.HelpBox(pending + " Pending combination(s) are excluded from uploads and deletion.",
                MessageType.Warning, true);
            EditorGUILayout.EndVertical();
            if (GUILayout.Button("Review", EditorStyles.miniButton, GUILayout.Width(68)))
            {
                tab = 1;
                Repaint();
            }
            EditorGUILayout.EndHorizontal();
        }

        internal static string PublishRunState(PublishRunSummary counts, bool active, bool paused)
        {
            if (paused) return "Paused";
            if (active) return "Running";
            if (counts.total == 0) return "No operations";
            if (counts.canceled == counts.total && counts.failed == 0) return "Canceled";
            return counts.processed < counts.total || counts.failed > 0 || counts.canceled > 0 ? "Partial" : "Complete";
        }

        string CurrentPublishOperation(out float progress, out bool hasProgress)
        {
            progress = 0f;
            hasProgress = false;
            foreach (string key in settings.runPlatformKeys)
            {
                var state = settings.platforms.FirstOrDefault(x => DemoPipeline.RunPlatformKey(x) == key);
                if (state == null) continue;
                bool current = state.build == OperationStatus.Building || state.upload == OperationStatus.Uploading ||
                    state.upload == OperationStatus.Verifying;
                if (!current) continue;
                string operation = state.upload == OperationStatus.Verifying ? "Verifying upload" :
                    state.upload == OperationStatus.Uploading ? "Uploading" : "Building";
                progress = state.progress;
                hasProgress = true;
                var combination = settings.FindCombination(state.combinationId);
                return (settings.DisplayName(combination) ?? state.combinationId) + " · " +
                    PlatformHeader(state.platform) + " · " + operation;
            }
            foreach (string key in settings.runDeletionKeys)
            {
                var deletion = settings.FindDeletionByKey(key);
                if (deletion == null || deletion.status != DeletionStatus.Deleting && deletion.status != DeletionStatus.Verifying) continue;
                progress = deletion.progress;
                hasProgress = true;
                return (deletion.historicalName ?? deletion.combinationId) + " · All platforms · " +
                    (deletion.status == DeletionStatus.Verifying ? "Verifying deletion" : "Deleting");
            }
            foreach (string key in settings.runPlatformKeys)
            {
                var state = settings.platforms.FirstOrDefault(x => DemoPipeline.RunPlatformKey(x) == key);
                if (state == null || state.build != OperationStatus.Queued && state.upload != OperationStatus.Queued) continue;
                string operation = state.build == OperationStatus.Queued ? "Build queued" : "Upload queued";
                var combination = settings.FindCombination(state.combinationId);
                return (settings.DisplayName(combination) ?? state.combinationId) + " · " +
                    PlatformHeader(state.platform) + " · " + operation;
            }
            foreach (string key in settings.runDeletionKeys)
            {
                var deletion = settings.FindDeletionByKey(key);
                if (deletion == null || deletion.status != DeletionStatus.Queued) continue;
                return (deletion.historicalName ?? deletion.combinationId) + " · All platforms · Deletion queued";
            }
            return "";
        }

        void DrawPublishTable(List<PublishMatrixRow> rows)
        {
            bool showError = !string.IsNullOrEmpty(settings.errorCombinationId);
            if (Event.current.type == EventType.Repaint)
            {
                publishGuiScreenOrigin = GUIUtility.GUIToScreenPoint(Vector2.zero);
                PublishTableRectForTests = Rect.zero;
                PublishMatrixRectForTests = Rect.zero;
                PublishErrorDividerRectForTests = Rect.zero;
                PublishErrorPaneRectForTests = Rect.zero;
                PublishErrorCountRectForTests = Rect.zero;
                PublishErrorPreviousRectForTests = Rect.zero;
                PublishErrorNextRectForTests = Rect.zero;
                PublishErrorCloseRectForTests = Rect.zero;
                PublishErrorScrollRectForTests = Rect.zero;
                PublishErrorTitleRectForTests = Rect.zero;
                PublishErrorStageRectForTests = Rect.zero;
                PublishErrorMessageRectForTests = Rect.zero;
                PublishErrorTargetRectForTests = Rect.zero;
                PublishErrorRawFoldoutRectForTests = Rect.zero;
                PublishErrorRawLogRectForTests = Rect.zero;
                PublishErrorCopyRectForTests = Rect.zero;
                PublishErrorRetryRectForTests = Rect.zero;
                PublishErrorRenderedTextForTests = "";
                PublishFailureButtonRectsForTests.Clear();
            }

            Rect matrixArea = GUILayoutUtility.GetRect(0f, showError ? 96f : 0f,
                GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            activePublishMatrixRect = matrixArea;
            DrawPublishMatrix(matrixArea, rows);
            if (Event.current.type == EventType.Repaint)
                PublishMatrixRectForTests = matrixArea;

            if (showError)
            {
                // Reserve wrapped header/footer space before clamping the pane; the matrix keeps 96 px minimum.
                float frameReserve = EditorGUIUtility.singleLineHeight * 7f +
                    EditorGUIUtility.standardVerticalSpacing * 10f;
                float visiblePaneHeight = ClampErrorPaneHeight(Mathf.Max(0f, position.height - frameReserve));
                Rect separator = GUILayoutUtility.GetRect(0f, PublishPaneDividerHeight, GUILayout.ExpandWidth(true),
                    GUILayout.Height(PublishPaneDividerHeight));
                if (Event.current.type == EventType.Repaint)
                    PublishErrorDividerRectForTests = separator;
                HandleErrorPaneResize(separator, new Rect(matrixArea.x, matrixArea.y, matrixArea.width,
                    matrixArea.height + separator.height + visiblePaneHeight));
                EditorGUI.DrawRect(separator, EditorGUIUtility.isProSkin ? new Color(.30f, .30f, .30f) : new Color(.60f, .60f, .60f));
                DrawPublishErrorPane(visiblePaneHeight);
            }
            else if (Event.current.type == EventType.Repaint)
            {
                PublishTableRectForTests = PublishMatrixRectForTests;
            }
        }

        void DrawPublishMatrix(Rect area, List<PublishMatrixRow> rows)
        {
            bool selectionVisible = rows.Count > 0 && !settings.showRunResults && !DemoPipeline.HasWork(settings);
            activePublishRows = rows;
            if (publishTree == null)
                publishTree = new PublishMatrixTreeView(publishTreeState, GetPublishHeaderSelection,
                    PublishHeaderHasTargets, SetPublishHeaderSelection, MeasurePublishRow,
                    DrawPublishCell, () => followActiveRows = false, Repaint);
            publishTree.SetRows(rows, selectionVisible);
            publishTree.Draw(area);
            if (rows.Count == 0)
            {
                float emptyTop = area.y + publishTree.Header.height + 10f;
                string emptyMessage = settings.showRunResults
                    ? "No operations are in this run snapshot."
                    : "No eligible uploads or published avatar deletions are available.";
                EditorGUI.LabelField(new Rect(area.x + 10f, emptyTop, Mathf.Max(1f, area.width - 20f),
                    Mathf.Max(EditorGUIUtility.singleLineHeight, area.yMax - emptyTop - 8f)),
                    emptyMessage, EditorStyles.wordWrappedMiniLabel);
            }

            if (publishErrorNeedsScroll)
            {
                PublishMatrixRow errorRow = rows.FirstOrDefault(IsCurrentErrorRow);
                if (errorRow != null) publishTree.SelectAndFrameKey(errorRow.key);
                publishErrorNeedsScroll = false;
            }
            else if (followActiveRows && settings.showRunResults)
            {
                PublishMatrixRow active = rows.FirstOrDefault(IsActivePublishRow);
                if (active != null) publishTree.FrameKeyIfNotVisible(active.key);
            }
        }

        PublishSelectionAggregate GetPublishHeaderSelection(int column)
        {
            if (column == PublishMatrixTreeView.AvatarColumn)
                return PublishMatrixProjection.AggregateWholeTable(activePublishRows);
            int platformIndex = column - PublishMatrixTreeView.FirstPlatformColumn;
            if (platformIndex < 0 || platformIndex >= AvatarPresetSettings.AllPlatforms.Length)
                return new PublishSelectionAggregate(false, false, false);
            return PublishMatrixProjection.Aggregate(activePublishRows.Where(row => !row.isDeletion)
                .Select(row => row.platforms[platformIndex]).Where(state => state != null).Select(state => state.selected));
        }

        bool PublishHeaderHasTargets(int column)
        {
            if (column == PublishMatrixTreeView.AvatarColumn) return activePublishRows.Count > 0;
            int platformIndex = column - PublishMatrixTreeView.FirstPlatformColumn;
            return platformIndex >= 0 && platformIndex < AvatarPresetSettings.AllPlatforms.Length &&
                activePublishRows.Any(row => !row.isDeletion && row.platforms[platformIndex] != null);
        }

        void SetPublishHeaderSelection(int column, bool selected)
        {
            if (column == PublishMatrixTreeView.AvatarColumn) SetWholeMatrix(selected);
            else SetPublishColumn(AvatarPresetSettings.AllPlatforms[column - PublishMatrixTreeView.FirstPlatformColumn], selected);
        }

        float MeasurePublishRow(PublishMatrixRow row, float avatarColumnWidth)
        {
            bool selectionVisible = activePublishRows.Count > 0 && !settings.showRunResults && !DemoPipeline.HasWork(settings);
            float avatarTextWidth = Mathf.Max(40f, avatarColumnWidth - (selectionVisible ? 51f : 30f));
            string name = row.name ?? "(unnamed)";
            float nameHeight = EditorStyles.wordWrappedLabel.CalcHeight(new GUIContent(name), avatarTextWidth);
            float avatarHeight = nameHeight + 8f;
            if (row.isDeletion)
            {
                string reason = row.deletion.reason == DeletionReason.Disabled ? "Disabled · published avatar" : "Combination removed · published avatar";
                avatarHeight += EditorGUIUtility.standardVerticalSpacing +
                    EditorStyles.wordWrappedMiniLabel.CalcHeight(new GUIContent(reason), avatarTextWidth);
            }

            int platformLines = 1;
            if (row.isDeletion)
            {
                if (!settings.showRunResults)
                    platformLines = row.deletion.status == DeletionStatus.DeleteFailed ? 3 : 2;
                else if (PublishMatrixProjection.IsParticipant(settings, row)) platformLines = 2;
                else if (row.deletion.status == DeletionStatus.DeleteFailed) platformLines = 2;
            }
            else if (!settings.showRunResults)
                platformLines = row.platforms.Any(HasPublishFailure) ? 2 : 1;
            else if (PublishMatrixProjection.IsParticipant(settings, row) ||
                row.platforms.Any(state => state != null && !PublishMatrixProjection.IsPlatformParticipant(settings, state) && HasPublishFailure(state)))
                platformLines = 2;

            float lineHeight = EditorGUIUtility.singleLineHeight;
            float platformHeight = platformLines * lineHeight + (platformLines - 1) * EditorGUIUtility.standardVerticalSpacing + 8f;
            return Mathf.Max(avatarHeight, platformHeight, lineHeight + EditorGUIUtility.standardVerticalSpacing * 2f);
        }

        void DrawPublishCell(PublishMatrixRow row, int column, Rect cell, Rect rowRect)
        {
            if (column == PublishMatrixTreeView.AvatarColumn)
            {
                DrawPublishAvatarCell(row, cell);
                return;
            }
            if (row.isDeletion)
            {
                if (column == PublishMatrixTreeView.MergedPlatformsColumn) DrawPublishDeletionCell(row, cell);
                return;
            }
            int index = column - PublishMatrixTreeView.FirstPlatformColumn;
            if (index >= 0 && index < row.platforms.Length && row.platforms[index] != null)
                DrawPublishPlatformCell(row, row.platforms[index], cell);
        }

        void DrawPublishAvatarCell(PublishMatrixRow row, Rect cell)
        {
            float top = cell.y + 3f;
            float x = cell.x + 4f;
            bool selectionVisible = activePublishRows.Count > 0 && !settings.showRunResults && !DemoPipeline.HasWork(settings);
            if (selectionVisible)
            {
                var aggregate = row.isDeletion
                    ? new PublishSelectionAggregate(row.deletion.selected, row.deletion.selected, false)
                    : PublishMatrixProjection.Aggregate(row.platforms.Select(state => state != null && state.selected));
                bool next = DrawPublishCheckbox(new Rect(x, top, 18f, EditorGUIUtility.singleLineHeight), aggregate.all,
                    aggregate.mixed, "Publish_Row_" + SafeControlPart(row.key),
                    row.isDeletion ? "Select or clear this avatar deletion" : "Select or clear this avatar's platform uploads");
                if (next != aggregate.all) SetPublishRow(row, next);
                x += 21f;
            }

            Rect infoRect = new Rect(cell.xMax - 23f, top, 19f, EditorGUIUtility.singleLineHeight);
            float nameWidth = Mathf.Max(24f, infoRect.x - x - 3f);
            string name = row.name ?? "(unnamed)";
            float nameHeight = EditorStyles.wordWrappedLabel.CalcHeight(new GUIContent(name), nameWidth);
            GUI.Label(new Rect(x, top, nameWidth, nameHeight), name, EditorStyles.wordWrappedLabel);
            if (GUI.Button(infoRect, new GUIContent("i", "Show combination and Blueprint IDs"), EditorStyles.miniButton))
            {
                float popupWidth = PublishIdsPopup.WidthForAvailable(position.width);
                Rect editorScreenRect = GUIUtility.GUIToScreenRect(new Rect(0f, 0f, position.width, position.height));
                Rect anchor = GUIUtility.GUIToScreenRect(infoRect);
                anchor.x = PrototypeLayout.ClampPublishPopupX(anchor.x, editorScreenRect.x, editorScreenRect.width, popupWidth);
                PopupWindow.Show(anchor, new PublishIdsPopup(row.combinationId, row.blueprintId, popupWidth));
            }
            if (row.isDeletion)
            {
                string reason = row.deletion.reason == DeletionReason.Disabled ? "Disabled · published avatar" : "Combination removed · published avatar";
                float reasonHeight = EditorStyles.wordWrappedMiniLabel.CalcHeight(new GUIContent(reason), nameWidth);
                GUI.Label(new Rect(x, top + nameHeight + EditorGUIUtility.standardVerticalSpacing,
                    nameWidth, reasonHeight), reason, EditorStyles.wordWrappedMiniLabel);
            }
        }

        void DrawPublishPlatformCell(PublishMatrixRow row, PlatformRecord state, Rect cell)
        {
            float x = cell.x + 4f;
            float width = Mathf.Max(20f, cell.width - 8f);
            float line = EditorGUIUtility.singleLineHeight;
            float gap = EditorGUIUtility.standardVerticalSpacing;
            float top = cell.y + 3f;
            bool failed = HasPublishFailure(state);
            if (!settings.showRunResults)
            {
                bool next = DrawPublishCheckbox(new Rect(x, top, 18f, line), state.selected, false,
                    "Publish_Target_" + SafeControlPart(row.key) + "_" + state.platform,
                    "Select upload for " + (row.name ?? "avatar") + " on " + PlatformHeader(state.platform));
                if (next != state.selected) SetPublishTarget(state, next);
                GUI.Label(new Rect(x + 21f, top, Mathf.Max(1f, width - 21f), line),
                    FreshnessLabel(DemoPipeline.Freshness(state)), EditorStyles.miniLabel);
                if (failed)
                    DrawFailureButton(new Rect(x, top + line + gap, width, line), "! Previous failure",
                        "Open failure details. " + state.error, row.key, state.platform,
                        () => OpenUploadError(row, state.platform));
                return;
            }

            bool participant = PublishMatrixProjection.IsPlatformParticipant(settings, state);
            if (!participant)
            {
                Color previous = GUI.color;
                GUI.color = new Color(previous.r, previous.g, previous.b, .55f);
                GUI.Label(new Rect(x, top, width, line), "— Not in this run", EditorStyles.miniLabel);
                GUI.color = previous;
                if (failed)
                    DrawFailureButton(new Rect(x, top + line + gap, width, line), "! Previous failure",
                        "Open failure details. " + state.error, row.key, state.platform,
                        () => OpenUploadError(row, state.platform));
                return;
            }

            bool succeeded = state.upload == OperationStatus.Uploaded;
            if (failed)
                DrawFailureButton(new Rect(x, top, width, line), "! " + OperationLabel(state),
                    "Open failure details. " + state.error, row.key, state.platform,
                    () => OpenUploadError(row, state.platform));
            else
                DrawPublishStatus(new Rect(x, top, width, line),
                    succeeded ? "✓ Uploaded" : IsCanceled(state) ? "× Canceled" : OperationLabel(state),
                    succeeded, IsCanceled(state), false);

            if (state.build == OperationStatus.Building || state.upload == OperationStatus.Uploading ||
                state.upload == OperationStatus.Verifying)
            {
                Rect progressRect = new Rect(x, top + line + gap, Mathf.Max(12f, width - 39f), Mathf.Max(8f, line - 3f));
                EditorGUI.ProgressBar(progressRect, state.progress, "");
                GUI.Label(new Rect(progressRect.xMax + 3f, progressRect.y - 1f, 36f, line),
                    Mathf.RoundToInt(state.progress * 100f) + "%", EditorStyles.miniLabel);
            }
        }

        void DrawPublishDeletionCell(PublishMatrixRow row, Rect cell)
        {
            DeletionRecord deletion = row.deletion;
            bool participant = settings.showRunResults && PublishMatrixProjection.IsParticipant(settings, row);
            Color previous = GUI.color;
            bool muted = settings.showRunResults && !participant;
            Color tint = muted
                ? (EditorGUIUtility.isProSkin ? new Color(.55f, .55f, .55f, .08f) : new Color(.18f, .18f, .18f, .05f))
                : (EditorGUIUtility.isProSkin ? new Color(.92f, .42f, .37f, deletion.selected ? .17f : .10f) :
                    new Color(.72f, .15f, .12f, deletion.selected ? .12f : .07f));
            bool selectedError = IsCurrentErrorRow(row) && publishTree != null && publishTree.IsKeySelected(row.key);
            if (!selectedError) EditorGUI.DrawRect(cell, tint);

            float x = cell.x + 7f;
            float width = Mathf.Max(20f, cell.width - 14f);
            float line = EditorGUIUtility.singleLineHeight;
            float gap = EditorGUIUtility.standardVerticalSpacing;
            float top = cell.y + 3f;
            if (!settings.showRunResults)
            {
                GUIContent trash = EditorGUIUtility.IconContent("TreeEditor.Trash", "Delete avatar across all platforms");
                GUI.Label(new Rect(x, top, 18f, line), trash);
                GUI.Label(new Rect(x + 21f, top, Mathf.Max(1f, width - 21f), line), "Delete avatar · All platforms", EditorStyles.miniLabel);
                GUI.Label(new Rect(x + 21f, top + line + gap, Mathf.Max(1f, width - 21f), line),
                    deletion.selected ? "Selected" : "Not selected", EditorStyles.miniLabel);
                if (deletion.status == DeletionStatus.DeleteFailed)
                    DrawFailureButton(new Rect(x, top + (line + gap) * 2f, width, line), "! Delete failed",
                        "Open failure details. " + deletion.error, row.key, null,
                        () => OpenDeletionError(deletion));
                return;
            }

            if (!participant)
            {
                GUI.color = new Color(previous.r, previous.g, previous.b, .55f);
                GUI.Label(new Rect(x, top, width, line), "— Not in this run", EditorStyles.miniLabel);
                GUI.color = previous;
                if (deletion.status == DeletionStatus.DeleteFailed)
                    DrawFailureButton(new Rect(x, top + line + gap, width, line), "! Previous failure",
                        "Open failure details. " + deletion.error, row.key, null,
                        () => OpenDeletionError(deletion));
                return;
            }

            bool failed = deletion.status == DeletionStatus.DeleteFailed;
            bool succeeded = deletion.status == DeletionStatus.Deleted;
            if (failed)
                DrawFailureButton(new Rect(x, top, width, line), "! Delete failed",
                    "Open failure details. " + deletion.error, row.key, null,
                    () => OpenDeletionError(deletion));
            else
                DrawPublishStatus(new Rect(x, top, width, line), succeeded ? "✓ Deleted" : DeletionLabel(deletion.status),
                    succeeded, deletion.status == DeletionStatus.Canceled, false);
            if (deletion.status == DeletionStatus.Deleting || deletion.status == DeletionStatus.Verifying)
            {
                Rect progressRect = new Rect(x, top + line + gap, Mathf.Max(12f, width - 39f), Mathf.Max(8f, line - 3f));
                EditorGUI.ProgressBar(progressRect, deletion.progress, "");
                GUI.Label(new Rect(progressRect.xMax + 3f, progressRect.y - 1f, 36f, line),
                    Mathf.RoundToInt(deletion.progress * 100f) + "%", EditorStyles.miniLabel);
            }
        }

        void DrawFailureButton(Rect rect, string label, string message, string rowKey, UploadPlatform? platform,
            Action openDetails)
        {
            if (Event.current.type == EventType.Repaint)
            {
                Rect windowRect = rect;
                windowRect.position += activePublishMatrixRect.position +
                    new Vector2(0f, publishTree == null ? 0f : publishTree.Header.height);
                PublishFailureButtonRectsForTests.Add((rowKey, platform, windowRect));
            }
            Color previous = GUI.color;
            GUI.color = EditorGUIUtility.isProSkin ? new Color(1f, .55f, .50f) : new Color(.72f, .12f, .10f);
            if (GUI.Button(rect, new GUIContent(label, message), EditorStyles.miniButton)) openDetails();
            GUI.color = previous;
        }

        static bool HasPublishFailure(PlatformRecord state) => state != null &&
            (state.build == OperationStatus.BuildFailed || state.upload == OperationStatus.UploadFailed);

        static bool IsCanceled(PlatformRecord state) => state.build == OperationStatus.Canceled ||
            state.upload == OperationStatus.Canceled;

        bool IsActivePublishRow(PublishMatrixRow row)
        {
            if (!PublishMatrixProjection.IsParticipant(settings, row)) return false;
            return row.isDeletion
                ? row.deletion.status == DeletionStatus.Queued || row.deletion.status == DeletionStatus.Deleting ||
                    row.deletion.status == DeletionStatus.Verifying
                : row.platforms.Any(state => state != null && PublishMatrixProjection.IsPlatformParticipant(settings, state) &&
                    (state.build == OperationStatus.Queued || state.build == OperationStatus.Building || state.build == OperationStatus.Built ||
                     state.upload == OperationStatus.Queued || state.upload == OperationStatus.Uploading || state.upload == OperationStatus.Verifying));
        }

        static void DrawPublishStatus(Rect rect, string label, bool succeeded, bool canceled, bool muted)
        {
            Color old = GUI.color;
            if (succeeded) GUI.color = EditorGUIUtility.isProSkin ? new Color(.45f, .95f, .58f) : new Color(.12f, .48f, .24f);
            else if (canceled) GUI.color = EditorGUIUtility.isProSkin ? new Color(.92f, .75f, .38f) : new Color(.55f, .38f, .12f);
            else if (muted) GUI.color = new Color(GUI.color.r, GUI.color.g, GUI.color.b, .55f);
            GUI.Label(rect, label, EditorStyles.miniLabel);
            GUI.color = old;
        }

        static bool DrawPublishCheckbox(Rect rect, bool value, bool mixed, string controlName, string tooltip)
        {
            bool previous = EditorGUI.showMixedValue;
            try
            {
                EditorGUI.showMixedValue = mixed;
                GUI.SetNextControlName(controlName);
                return EditorGUI.Toggle(rect, new GUIContent("", tooltip), value, EditorStyles.toggle);
            }
            finally { EditorGUI.showMixedValue = previous; }
        }

        void SetPublishTarget(PlatformRecord state, bool selected)
        {
            if (!selected)
            {
                state.selected = false;
                state.selectionOverridden = true;
                Save("Deselect platform upload");
                return;
            }
            if (DemoPipeline.Freshness(state) == DemoFreshness.Latest && WarnForLatest(new[] { state }) != 0) return;
            state.selected = true;
            state.selectionOverridden = true;
            Save("Select platform upload");
        }

        void SetPublishRow(PublishMatrixRow row, bool selected)
        {
            if (row.isDeletion)
            {
                PublishMatrixProjection.SetRowSelection(row, selected, false);
                Save(selected ? "Select avatar deletion" : "Deselect avatar deletion");
                return;
            }
            var states = row.platforms.Where(x => x != null).ToList();
            int choice = selected ? WarnForLatest(states) : 0;
            if (selected && choice == 1) return;
            PublishMatrixProjection.SetRowSelection(row, selected, selected && choice == 2);
            Save(selected ? "Select avatar uploads" : "Deselect avatar uploads");
        }

        void SetPublishColumn(UploadPlatform platform, bool selected)
        {
            var rows = settings.showRunResults ? PublishMatrixProjection.BuildRunRows(settings) : PublishMatrixProjection.BuildSelectionRows(settings);
            var states = rows.Where(x => !x.isDeletion).Select(x => x.platforms[(int)platform]).Where(x => x != null).ToList();
            int choice = selected ? WarnForLatest(states) : 0;
            if (selected && choice == 1) return;
            PublishMatrixProjection.SetColumnSelection(rows, platform, selected, selected && choice == 2);
            Save(selected ? "Select platform column" : "Clear platform column");
        }

        void SetWholeMatrix(bool selected)
        {
            var rows = PublishMatrixProjection.BuildSelectionRows(settings);
            var plan = PublishMatrixProjection.CreateWholeSelectionPlan(rows, selected);
            bool disappearedDeletionConfirmed = plan.NewlySelectedRemovedCount == 0;
            if (!disappearedDeletionConfirmed)
            {
                int removed = plan.NewlySelectedRemovedCount;
                int disabled = plan.NewlySelectedDisabledCount;
                string detail = "This selects " + plan.NewlySelectedDeletionCount + " avatar deletion(s) as well as uploads.";
                if (disabled > 0) detail += " Disabled: " + disabled + ".";
                if (removed > 0) detail += " Combination removed: " + removed + ".";
                detail += " Deletion is avatar-wide and cannot be undone in this simulation. Continue?";
                disappearedDeletionConfirmed = EditorUtility.DisplayDialog("Select avatar deletions · SIMULATED", detail, "Select all operations", "Cancel");
            }
            if (!disappearedDeletionConfirmed) return;

            int choice = selected ? WarnForLatest(plan.UploadTargets) : 0;
            if (choice == 1) return;
            if (!plan.Apply(disappearedDeletionConfirmed, choice == 1, choice == 2)) return;
            Save(selected ? "Select all publish operations" : "Clear all publish operations");
        }

        int WarnForLatest(IEnumerable<PlatformRecord> states)
        {
            int count = DemoPipeline.CountNewLatestSelections(states);
            if (count == 0) return 0;
            return EditorUtility.DisplayDialogComplex("Latest targets warning · SIMULATED (" + count + ")",
                count + " newly selected target(s) are marked Latest in demo state. This is not a remote version check.",
                "Select all", "Cancel", "Select non-latest only");
        }

        void ResetPublishRecommendations()
        {
            PublishMatrixProjection.ResetRecommendations(settings);
            Save("Reset publish recommendations");
        }

        void DrawPublishFooter(int selectedOperations)
        {
            EditorGUILayout.BeginHorizontal();
            bool running = DemoPipeline.HasWork(settings);
            if (!settings.showRunResults)
            {
                if (GUILayout.Button("Reset recommendations", GUILayout.Width(150))) ResetPublishRecommendations();
                string armedFailure = ArmedPublishFailureLabel();
                float failureButtonWidth = armedFailure == "Failure tests" ? 112f : 188f;
                if (GUILayout.Button(new GUIContent(armedFailure,
                    "Failure injection is simulation-only and applies to the next matching run."),
                    GUILayout.Width(failureButtonWidth))) PublishFailureMenu();
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(selectedOperations == 0))
                {
                    bool synchronize = GUILayout.Button("Synchronize (" + selectedOperations + ")", GUILayout.Width(150));
                    PublishSynchronizeRectForTests = GUILayoutUtility.GetLastRect();
                    if (synchronize) StartPublishSimulation();
                }
            }
            else if (settings.sharedFailurePaused)
            {
                if (GUILayout.Button("Resume", GUILayout.Width(82)))
                {
                    DemoPipeline.ResumeAfterSharedFailure(settings);
                    Save("Resume shared simulation failure");
                }
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Cancel", GUILayout.Width(78)))
                {
                    DemoPipeline.Cancel(settings);
                    Save("Cancel simulated operations");
                }
            }
            else if (running)
            {
                if (GUILayout.Button(followActiveRows ? "Following" : "Follow rows", GUILayout.Width(92))) followActiveRows = true;
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("Cancel", GUILayout.Width(78)))
                {
                    DemoPipeline.Cancel(settings);
                    Save("Cancel simulated operations");
                }
            }
            else
            {
                if (GUILayout.Button("Back to selection", GUILayout.Width(130)))
                {
                    settings.showRunResults = false;
                    settings.runPlatformKeys.Clear();
                    settings.runDeletionKeys.Clear();
                    settings.runRowKeys.Clear();
                    settings.errorCombinationId = "";
                    settings.errorBlueprintId = "";
                    settings.errorIsDeletion = false;
                    Save("Return to publish selection");
                }
                int retryable = PublishMatrixProjection.RetryableCount(settings);
                var summary = PublishMatrixProjection.GetRunSummary(settings);
                if (retryable > 0 && GUILayout.Button(RetryPublishLabel(summary.failed, retryable), GUILayout.Width(206)))
                    StartPublishSimulation(true);
                GUILayout.FlexibleSpace();
            }
            EditorGUILayout.EndHorizontal();
        }

        internal static string RetryPublishLabel(int failed, int retryable)
        {
            if (failed > 0) return "Retry failed" + (retryable > failed ? " / unfinished" : "") + " (" + retryable + ")";
            return "Retry unfinished (" + retryable + ")";
        }

        string ArmedPublishFailureLabel()
        {
            if (settings.failNextBuild) return "Failure tests: Build armed";
            if (settings.failNextUpload) return "Failure tests: Upload armed";
            if (settings.failNextDelete) return "Failure tests: Delete armed";
            if (settings.failNextSharedFailure) return "Failure tests: Pause armed";
            return "Failure tests";
        }

        void StartPublishSimulation(bool retryOnly = false)
        {
            if (DemoPipeline.HasWork(settings)) return;
            if (retryOnly)
            {
                var allowed = new HashSet<string>(settings.runPlatformKeys, StringComparer.Ordinal);
                foreach (var combination in settings.combinations.Where(x => x.wasPresent && x.decision == CombinationDecision.Enabled))
                    DemoPipeline.Queue(settings, combination, false, true, allowed);
                DemoPipeline.QueueDeletion(settings, settings.runDeletionKeys, true);
                InjectPublishFailure(settings.runPlatformKeys, settings.runDeletionKeys);
                FinishPublishSimulation(true);
                return;
            }

            var rows = PublishMatrixProjection.BuildSelectionRows(settings);
            List<string> uploadKeys = rows.Where(x => !x.isDeletion).SelectMany(x => x.platforms)
                .Where(x => x != null && x.selected).Select(DemoPipeline.RunPlatformKey)
                .Distinct(StringComparer.Ordinal).ToList();
            List<PublishMatrixRow> deletionRows = rows.Where(x => x.isDeletion && x.deletion.selected).ToList();
            List<string> deletionKeys = deletionRows
                .Select(x => AvatarPresetSettings.DeletionKey(x.combinationId, x.blueprintId)).ToList();
            if (uploadKeys.Count + deletionKeys.Count == 0) return;
            List<string> rowKeys = rows.Select(x => x.key).ToList();
            if (deletionRows.Count == 0)
            {
                QueuePublishSimulation(uploadKeys, deletionKeys, rowKeys);
                return;
            }

            List<string> deletionNames = deletionRows.Select(row => row.name + " — " +
                (row.deletion.reason == DeletionReason.Disabled ? "Disabled" : "Combination removed")).ToList();
            if (!TryBeginPublishDeletionConfirmation()) return;
            var namesSnapshot = deletionNames.ToList();
            var uploadsSnapshot = uploadKeys.ToList();
            var deletionsSnapshot = deletionKeys.ToList();
            var rowsSnapshot = rowKeys.ToList();
            AvatarPresetSettings settingsSnapshot = settings;
            int lifecycleSnapshot = publishConfirmationLifecycle;
            EditorApplication.delayCall += () =>
            {
                if (this == null || !publishConfirmationOwnerActive || lifecycleSnapshot != publishConfirmationLifecycle) return;
                if (settings == null || settings != settingsSnapshot)
                {
                    publishDeletionConfirmationPending = false;
                    return;
                }
                PublishDeletionConfirmationWindow.ShowConfirmation(namesSnapshot, uploadsSnapshot.Count, confirmed =>
                {
                    CompletePublishDeletionConfirmation(confirmed, settingsSnapshot, lifecycleSnapshot,
                        uploadsSnapshot, deletionsSnapshot, rowsSnapshot);
                });
            };
        }

        internal bool TryBeginPublishDeletionConfirmation()
        {
            if (publishDeletionConfirmationPending) return false;
            publishDeletionConfirmationPending = true;
            return true;
        }

        internal void CompletePublishDeletionConfirmation(bool confirmed, AvatarPresetSettings settingsSnapshot,
            int lifecycleSnapshot, List<string> uploadKeys, List<string> deletionKeys, List<string> rowKeys)
        {
            if (this == null || !publishConfirmationOwnerActive || lifecycleSnapshot != publishConfirmationLifecycle) return;
            publishDeletionConfirmationPending = false;
            if (settings == null || settings != settingsSnapshot) return;
            if (confirmed && !DemoPipeline.HasWork(settingsSnapshot))
                QueuePublishSimulation(uploadKeys, deletionKeys, rowKeys);
        }

        void QueuePublishSimulation(List<string> uploadKeys, List<string> deletionKeys, List<string> rowKeys)
        {
            settings.runPlatformKeys = uploadKeys;
            settings.runDeletionKeys = deletionKeys;
            settings.runRowKeys = rowKeys;
            settings.showRunResults = true;
            var allowed = new HashSet<string>(settings.runPlatformKeys, StringComparer.Ordinal);
            foreach (var combination in settings.combinations.Where(x => x.wasPresent && x.decision == CombinationDecision.Enabled))
                DemoPipeline.Queue(settings, combination, true, false, allowed);
            DemoPipeline.QueueDeletion(settings, settings.runDeletionKeys);
            InjectPublishFailure(settings.runPlatformKeys, settings.runDeletionKeys);
            FinishPublishSimulation(false);
        }

        void FinishPublishSimulation(bool retryOnly)
        {
            if (settings.failNextSharedFailure && DemoPipeline.HasWork(settings))
            {
                settings.failNextSharedFailure = false;
                DemoPipeline.PauseForSharedFailure(settings);
            }
            Save(retryOnly ? "Retry simulated operations" : "Synchronize simulated operations");
        }

        void InjectPublishFailure(List<string> uploadKeys, List<string> deletionKeys)
        {
            var uploads = uploadKeys.Select(key => settings.platforms.FirstOrDefault(x => DemoPipeline.RunPlatformKey(x) == key)).Where(x => x != null).ToList();
            if (settings.failNextBuild)
            {
                var target = uploads.FirstOrDefault(x => x.build == OperationStatus.Queued);
                if (target != null) target.injectBuildFailure = true;
                settings.failNextBuild = false;
            }
            else if (settings.failNextUpload)
            {
                var target = uploads.FirstOrDefault(x => x.build == OperationStatus.Built && x.upload == OperationStatus.Queued) ??
                    uploads.FirstOrDefault(x => x.build == OperationStatus.Queued);
                if (target != null) target.injectUploadFailure = true;
                settings.failNextUpload = false;
            }
            if (settings.failNextDelete)
            {
                var deletion = deletionKeys.Select(settings.FindDeletionByKey).FirstOrDefault(x => x != null && x.status == DeletionStatus.Queued);
                if (deletion != null) deletion.injectFailure = true;
                settings.failNextDelete = false;
            }
        }

        void PublishFailureMenu()
        {
            var menu = new GenericMenu();
            menu.AddItem(new GUIContent("Inject next build failure"), false, () => ArmPublishFailure("build"));
            menu.AddItem(new GUIContent("Inject next upload failure"), false, () => ArmPublishFailure("upload"));
            menu.AddItem(new GUIContent("Inject next deletion failure"), false, () => ArmPublishFailure("delete"));
            menu.AddItem(new GUIContent("Inject shared pipeline pause"), false, () => ArmPublishFailure("shared"));
            menu.AddItem(new GUIContent("Clear failure injection"), false, () => ArmPublishFailure("clear"));
            menu.ShowAsContext();
        }

        void ArmPublishFailure(string kind)
        {
            settings.failNextBuild = kind == "build";
            settings.failNextUpload = kind == "upload";
            settings.failNextDelete = kind == "delete";
            settings.failNextSharedFailure = kind == "shared";
            Save(kind == "clear" ? "Clear simulated failure" : "Arm simulated " + kind + " failure");
        }

        static string OperationLabel(PlatformRecord state)
        {
            if (state.upload == OperationStatus.Verifying) return "Verifying";
            if (state.upload == OperationStatus.UploadFailed) return "Upload failed";
            if (state.build == OperationStatus.BuildFailed) return "Build failed";
            if (state.upload == OperationStatus.Uploaded) return "Uploaded";
            if (state.upload == OperationStatus.Uploading) return "Uploading";
            if (state.build == OperationStatus.Building) return "Building";
            if (state.build == OperationStatus.Canceled || state.upload == OperationStatus.Canceled) return "Canceled";
            if (state.build == OperationStatus.Queued || state.upload == OperationStatus.Queued) return "Queued";
            if (state.build == OperationStatus.Built) return "Built";
            return "Waiting";
        }

        static string DeletionLabel(DeletionStatus status)
        {
            switch (status)
            {
                case DeletionStatus.Queued: return "Queued for deletion";
                case DeletionStatus.Deleting: return "Deleting";
                case DeletionStatus.Verifying: return "Verifying deletion";
                case DeletionStatus.Deleted: return "Deleted";
                case DeletionStatus.DeleteFailed: return "Delete failed";
                case DeletionStatus.Canceled: return "× Canceled";
                default: return "Deletion selected";
            }
        }

        static string FreshnessLabel(DemoFreshness freshness)
        {
            switch (freshness)
            {
                case DemoFreshness.New: return "New";
                case DemoFreshness.Changed: return "Changed";
                case DemoFreshness.Latest: return "Latest";
                default: return "Unknown";
            }
        }

        static string PlatformHeader(UploadPlatform platform) => platform == UploadPlatform.IOS ? "iOS" : platform.ToString();
        static string SafeControlPart(string value) => string.IsNullOrEmpty(value) ? "empty" : value.Replace("-", "_").Replace("|", "_").Replace("\u001f", "_");

        void OpenUploadError(PublishMatrixRow row, UploadPlatform platform)
        {
            settings.errorCombinationId = row.combinationId;
            settings.errorBlueprintId = row.blueprintId;
            settings.errorPlatform = platform;
            settings.errorIsDeletion = false;
            followActiveRows = false;
            publishErrorNeedsScroll = true;
            Save("Open simulated operation error");
        }

        void OpenDeletionError(DeletionRecord deletion)
        {
            settings.errorCombinationId = deletion.combinationId;
            settings.errorBlueprintId = deletion.blueprintId;
            settings.errorPlatform = UploadPlatform.Windows;
            settings.errorIsDeletion = true;
            followActiveRows = false;
            publishErrorNeedsScroll = true;
            Save("Open simulated deletion error");
        }

        void DrawPublishErrorPane(float paneHeight)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox, GUILayout.ExpandWidth(true), GUILayout.Height(paneHeight));
            EditorGUILayout.BeginHorizontal();
            var errors = BuildPublishErrors();
            int currentIndex = FindCurrentPublishError(errors);
            GUILayout.Label("Error details · SIMULATION", EditorStyles.boldLabel, GUILayout.ExpandWidth(true));
            GUILayout.Label(errors.Count == 0 ? "0 / 0" : (currentIndex + 1) + " / " + errors.Count,
                EditorStyles.miniLabel, GUILayout.Width(40f));
            if (Event.current.type == EventType.Repaint)
                PublishErrorCountRectForTests = ToPublishWindowRect(GUILayoutUtility.GetLastRect());
            using (new EditorGUI.DisabledScope(!PublishMatrixProjection.CanNavigateErrors(errors.Count)))
            {
                if (GUILayout.Button("Previous", EditorStyles.miniButton, GUILayout.Width(58f))) NavigatePublishError(-1);
                if (Event.current.type == EventType.Repaint)
                    PublishErrorPreviousRectForTests = ToPublishWindowRect(GUILayoutUtility.GetLastRect());
                if (GUILayout.Button("Next", EditorStyles.miniButton, GUILayout.Width(42f))) NavigatePublishError(1);
                if (Event.current.type == EventType.Repaint)
                    PublishErrorNextRectForTests = ToPublishWindowRect(GUILayoutUtility.GetLastRect());
            }
            bool close = GUILayout.Button(new GUIContent("×", "Close error details"), EditorStyles.miniButton, GUILayout.Width(24f));
            if (Event.current.type == EventType.Repaint)
                PublishErrorCloseRectForTests = ToPublishWindowRect(GUILayoutUtility.GetLastRect());
            EditorGUILayout.EndHorizontal();
            if (close)
            {
                settings.errorCombinationId = "";
                settings.errorBlueprintId = "";
                settings.errorIsDeletion = false;
                publishErrorNeedsScroll = false;
                Save("Close simulated error details");
            }

            errorDetailScroll = EditorGUILayout.BeginScrollView(errorDetailScroll,
                GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            DrawPublishErrorBody();
            EditorGUILayout.EndScrollView();
            // The scroll view is a layout group; its allocated rect is available from the parent after it closes.
            if (Event.current.type == EventType.Repaint)
                PublishErrorScrollRectForTests = ToPublishWindowRect(GUILayoutUtility.GetLastRect());
            EditorGUILayout.EndVertical();
            if (Event.current.type == EventType.Repaint)
            {
                PublishErrorPaneRectForTests = ToPublishWindowRect(GUILayoutUtility.GetLastRect());
                PublishTableRectForTests = Rect.MinMaxRect(PublishMatrixRectForTests.xMin,
                    PublishMatrixRectForTests.yMin, PublishErrorPaneRectForTests.xMax,
                    PublishErrorPaneRectForTests.yMax);
            }
        }

        Rect ToPublishWindowRect(Rect guiRect)
        {
            Vector2 minimum = GUIUtility.GUIToScreenPoint(guiRect.min) - publishGuiScreenOrigin;
            Vector2 maximum = GUIUtility.GUIToScreenPoint(guiRect.max) - publishGuiScreenOrigin;
            return Rect.MinMaxRect(minimum.x, minimum.y, maximum.x, maximum.y);
        }

        sealed class PublishErrorDetails
        {
            internal string title;
            internal string platform;
            internal string stage;
            internal string attempt;
            internal string message;
            internal string targetName;
            internal string rawLog;
            internal GameObject target;
        }

        PublishErrorDetails GetPublishErrorDetails()
        {
            if (settings.errorIsDeletion)
            {
                var deletion = settings.FindDeletion(settings.errorCombinationId, settings.errorBlueprintId);
                return new PublishErrorDetails
                {
                    title = deletion?.historicalName ?? settings.errorCombinationId,
                    platform = "All platforms · avatar-wide deletion",
                    stage = "Delete",
                    attempt = deletion?.attemptId ?? "unavailable",
                    message = deletion?.error ?? "Deletion details are unavailable.",
                    targetName = "not identifiable in demo",
                    rawLog = deletion?.rawLog ?? ""
                };
            }

            var state = settings.FindPlatform(settings.errorCombinationId, settings.errorPlatform);
            var combination = settings.FindCombination(settings.errorCombinationId);
            GameObject target = state == null ? null : AvatarPresetSettings.Resolve(state.errorTargetId);
            return new PublishErrorDetails
            {
                title = settings.DisplayName(combination) ?? settings.errorCombinationId,
                platform = PlatformHeader(settings.errorPlatform),
                stage = state != null && state.build == OperationStatus.BuildFailed ? "Build" : "Upload",
                attempt = state?.attemptId ?? "unavailable",
                message = state?.error ?? "Operation details are unavailable.",
                targetName = target ? target.name : "not identifiable in demo",
                rawLog = state?.rawLog ?? "",
                target = target
            };
        }

        void DrawPublishErrorBody()
        {
            PublishErrorDetails details = GetPublishErrorDetails();
            EditorGUILayout.LabelField(details.title + " · " + details.platform, EditorStyles.boldLabel);
            if (Event.current.type == EventType.Repaint)
                PublishErrorTitleRectForTests = ToPublishWindowRect(GUILayoutUtility.GetLastRect());
            EditorGUILayout.LabelField("Failed stage: " + details.stage + " · attempt " + details.attempt,
                EditorStyles.wordWrappedMiniLabel);
            if (Event.current.type == EventType.Repaint)
                PublishErrorStageRectForTests = ToPublishWindowRect(GUILayoutUtility.GetLastRect());
            EditorGUILayout.LabelField(details.message, EditorStyles.wordWrappedLabel);
            if (Event.current.type == EventType.Repaint)
                PublishErrorMessageRectForTests = ToPublishWindowRect(GUILayoutUtility.GetLastRect());
            EditorGUILayout.LabelField("Related target: " + details.targetName, EditorStyles.wordWrappedMiniLabel);
            if (Event.current.type == EventType.Repaint)
                PublishErrorTargetRectForTests = ToPublishWindowRect(GUILayoutUtility.GetLastRect());
            if (details.target && GUILayout.Button("Select related source object", EditorStyles.miniButton, GUILayout.Width(220f)))
                Selection.activeGameObject = details.target;

            showRawLog = EditorGUILayout.Foldout(showRawLog, "Raw log", true);
            if (Event.current.type == EventType.Repaint)
                PublishErrorRawFoldoutRectForTests = ToPublishWindowRect(GUILayoutUtility.GetLastRect());
            if (showRawLog)
            {
                string rawLog = details.rawLog ?? "";
                float availableWidth = Mathf.Max(100f, position.width - 48f);
                float logHeight = Mathf.Max(52f, EditorStyles.textArea.CalcHeight(new GUIContent(rawLog), availableWidth));
                EditorGUILayout.SelectableLabel(rawLog, EditorStyles.textArea,
                    GUILayout.ExpandWidth(true), GUILayout.Height(logHeight));
                if (Event.current.type == EventType.Repaint)
                    PublishErrorRawLogRectForTests = ToPublishWindowRect(GUILayoutUtility.GetLastRect());
                if (GUILayout.Button("Copy raw log", EditorStyles.miniButton, GUILayout.Width(110f)))
                    EditorGUIUtility.systemCopyBuffer = rawLog;
                if (Event.current.type == EventType.Repaint)
                    PublishErrorCopyRectForTests = ToPublishWindowRect(GUILayoutUtility.GetLastRect());
            }
            EditorGUILayout.LabelField("Retry queues only failed or unfinished operations in the confirmed run snapshot. " +
                "Successful operations are not replayed.", EditorStyles.wordWrappedMiniLabel);
            if (Event.current.type == EventType.Repaint)
            {
                PublishErrorRetryRectForTests = ToPublishWindowRect(GUILayoutUtility.GetLastRect());
                PublishErrorRenderedTextForTests = details.title + "\n" + details.platform + "\n" + details.stage +
                    "\n" + details.message + "\n" + details.targetName + "\n" + details.rawLog;
            }
        }

        List<(bool deletion, string combinationId, UploadPlatform platform, string blueprintId)> BuildPublishErrors()
        {
            var errors = new List<(bool deletion, string combinationId, UploadPlatform platform, string blueprintId)>();
            var rows = settings.showRunResults ? PublishMatrixProjection.BuildRunRows(settings) : PublishMatrixProjection.BuildSelectionRows(settings);
            foreach (var row in rows)
            {
                if (row.isDeletion && row.deletion.status == DeletionStatus.DeleteFailed)
                    errors.Add((true, row.combinationId, UploadPlatform.Windows, row.blueprintId));
                else if (!row.isDeletion)
                    foreach (var state in row.platforms.Where(x => x != null &&
                        (x.build == OperationStatus.BuildFailed || x.upload == OperationStatus.UploadFailed)))
                        errors.Add((false, state.combinationId, state.platform, row.blueprintId));
            }
            return errors;
        }

        int FindCurrentPublishError(List<(bool deletion, string combinationId, UploadPlatform platform, string blueprintId)> errors)
        {
            return errors.FindIndex(x => PublishMatrixProjection.SameErrorIdentity(x.deletion, x.combinationId,
                x.platform, x.blueprintId, settings.errorIsDeletion, settings.errorCombinationId,
                settings.errorPlatform, settings.errorBlueprintId));
        }

        float ClampErrorPaneHeight(float availableHeight)
        {
            return PrototypeLayout.ClampPublishPaneHeight(settings.errorDetailHeight, availableHeight);
        }

        void HandleErrorPaneResize(Rect divider, Rect area)
        {
            Event current = Event.current;
            EditorGUIUtility.AddCursorRect(divider, MouseCursor.ResizeVertical);
            if (current.type == EventType.MouseDown && current.button == 0 && divider.Contains(current.mousePosition))
            {
                draggingPublishErrorPane = true;
                current.Use();
            }
            else if (draggingPublishErrorPane && current.type == EventType.MouseDrag)
            {
                float requested = area.yMax - current.mousePosition.y - PublishPaneDividerHeight;
                settings.errorDetailHeight = PrototypeLayout.ClampPublishPaneHeight(requested, area.height);
                EditorUtility.SetDirty(settings);
                ScheduleSave();
                current.Use();
                Repaint();
            }
            else if (draggingPublishErrorPane && current.type == EventType.MouseUp)
            {
                draggingPublishErrorPane = false;
                current.Use();
            }
        }

        void NavigatePublishError(int direction)
        {
            var errors = BuildPublishErrors();
            if (errors.Count == 0) return;
            int at = FindCurrentPublishError(errors);
            int next = PublishMatrixProjection.NextErrorIndex(at, direction, errors.Count);
            settings.errorIsDeletion = errors[next].deletion;
            settings.errorCombinationId = errors[next].combinationId;
            settings.errorBlueprintId = errors[next].blueprintId;
            settings.errorPlatform = errors[next].platform;
            followActiveRows = false;
            publishErrorNeedsScroll = true;
            Save("Navigate simulated errors");
        }

        bool IsCurrentErrorRow(PublishMatrixRow row)
        {
            return settings.errorIsDeletion
                ? row.isDeletion && row.combinationId == settings.errorCombinationId && row.blueprintId == settings.errorBlueprintId
                : !row.isDeletion && row.combinationId == settings.errorCombinationId && row.blueprintId == settings.errorBlueprintId &&
                    row.platforms.Any(x => x != null && x.platform == settings.errorPlatform);
        }
    }

    sealed class PublishIdsPopup : PopupWindowContent
    {
        readonly string combinationId;
        readonly string blueprintId;
        readonly float width;

        internal PublishIdsPopup(string combinationId, string blueprintId, float width)
        {
            this.combinationId = combinationId ?? "";
            this.blueprintId = blueprintId ?? "";
            this.width = width;
        }

        internal static float WidthForAvailable(float availableWidth) => Mathf.Clamp(availableWidth - 32f, 240f, 360f);

        public override Vector2 GetWindowSize() => new Vector2(width, 166f);

        public override void OnGUI(Rect rect)
        {
            float width = Mathf.Max(1f, rect.width - 8f);
            GUILayout.Label("Identity · SIMULATION", EditorStyles.boldLabel);
            DrawId("Combination ID", combinationId, width);
            DrawId("Blueprint ID", string.IsNullOrEmpty(blueprintId) ? "Not assigned" : blueprintId, width);
        }

        static void DrawId(string label, string value, float width)
        {
            EditorGUILayout.LabelField(label, EditorStyles.miniLabel);
            EditorGUILayout.BeginHorizontal();
            float copyWidth = 48f;
            float textWidth = Mathf.Max(1f, width - copyWidth - 6f);
            float textHeight = Mathf.Max(20f, EditorStyles.wordWrappedLabel.CalcHeight(new GUIContent(value), textWidth));
            EditorGUILayout.SelectableLabel(value, EditorStyles.wordWrappedLabel, GUILayout.Width(textWidth), GUILayout.Height(textHeight));
            if (GUILayout.Button("Copy", EditorStyles.miniButton, GUILayout.Width(copyWidth), GUILayout.Height(20f)))
                EditorGUIUtility.systemCopyBuffer = value;
            EditorGUILayout.EndHorizontal();
        }
    }
}
