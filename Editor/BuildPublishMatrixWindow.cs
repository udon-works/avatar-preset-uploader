using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace UdonWorks.AvatarPresetUploader
{
    public sealed partial class AvatarPresetUploaderWindow
    {
        const float PublishHeaderHeight = 38f;
        const float PublishRowMinimumHeight = 68f;
        const float PublishPaneDividerHeight = 6f;
        bool draggingPublishErrorPane;
        bool publishErrorNeedsScroll;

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
            Rect area = GUILayoutUtility.GetRect(0f, 0f, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            if (area.width <= 0f || area.height <= 0f) return;
            bool showError = !string.IsNullOrEmpty(settings.errorCombinationId);
            float visiblePaneHeight = showError ? ClampErrorPaneHeight(area.height) : 0f;
            float divider = showError ? PublishPaneDividerHeight : 0f;
            Rect matrixArea = new Rect(area.x, area.y, area.width, Mathf.Max(1f, area.height - visiblePaneHeight - divider));
            DrawPublishMatrix(matrixArea, rows);
            if (showError)
            {
                Rect separator = new Rect(area.x, matrixArea.yMax, area.width, divider);
                HandleErrorPaneResize(separator, area);
                EditorGUI.DrawRect(separator, EditorGUIUtility.isProSkin ? new Color(.30f, .30f, .30f) : new Color(.60f, .60f, .60f));
                Rect pane = new Rect(area.x, separator.yMax, area.width, Mathf.Max(1f, area.yMax - separator.yMax));
                DrawPublishErrorPane(pane);
            }
        }

        void DrawPublishMatrix(Rect area, List<PublishMatrixRow> rows)
        {
            float width = Mathf.Max(1f, area.width);
            float contentWidth = PrototypeLayout.CombinationViewportContentWidth(width,
                PrototypeLayout.ScrollbarGutter(GUI.skin.verticalScrollbar, 16f));
            float nameWidth = PrototypeLayout.PublishNameColumnWidth(contentWidth);
            float checkWidth = 25f;
            float infoWidth = 22f;
            float nameX = 5f + checkWidth;
            float infoX = nameX + nameWidth + 3f;
            float platformX = infoX + infoWidth + 3f;
            float platformWidth = PrototypeLayout.PublishPlatformColumnWidth(contentWidth, nameWidth);
            Rect header = new Rect(area.x, area.y, width, PublishHeaderHeight);
            GUI.Box(header, GUIContent.none, EditorStyles.toolbar);
            bool selectionVisible = rows.Count > 0 && !settings.showRunResults && !DemoPipeline.HasWork(settings);
            if (selectionVisible)
            {
                var aggregate = PublishMatrixProjection.AggregateWholeTable(rows);
                bool next = DrawPublishCheckbox(new Rect(header.x + 3f, header.y + 9f, 19f, 19f), aggregate.all, aggregate.mixed,
                    "Publish_All", "Select or clear all platform uploads and deletion candidates");
                if (next != aggregate.all) SetWholeMatrix(next);
                GUI.Label(new Rect(header.x + nameX, header.y + 9f, nameWidth, 19f), "Avatar", EditorStyles.boldLabel);
            }
            else GUI.Label(new Rect(header.x + nameX, header.y + 9f, nameWidth, 19f), "Avatar", EditorStyles.boldLabel);
            for (int index = 0; index < AvatarPresetSettings.AllPlatforms.Length; index++)
            {
                float x = header.x + platformX + index * platformWidth;
                if (selectionVisible)
                {
                    UploadPlatform platform = AvatarPresetSettings.AllPlatforms[index];
                    var states = rows.Where(x => !x.isDeletion).Select(x => x.platforms[index]).Where(x => x != null).ToList();
                    var aggregate = PublishMatrixProjection.Aggregate(states.Select(state => state.selected));
                    bool next = DrawPublishCheckbox(new Rect(x + 2f, header.y + 9f, 19f, 19f), aggregate.all, aggregate.mixed,
                        "Publish_Column_" + platform, "Select or clear uploads for " + PlatformHeader(platform));
                    if (next != aggregate.all) SetPublishColumn(platform, next);
                }
                GUI.Label(new Rect(x + (selectionVisible ? 23f : 4f), header.y + 9f,
                    platformWidth - (selectionVisible ? 25f : 8f), 19f),
                    PlatformHeader(AvatarPresetSettings.AllPlatforms[index]), EditorStyles.boldLabel);
            }

            Rect viewport = new Rect(area.x, header.yMax, area.width, Mathf.Max(1f, area.height - header.height));
            if (rows.Count == 0)
            {
                GUI.Label(new Rect(viewport.x + 12f, viewport.y + 12f, Mathf.Max(1f, viewport.width - 24f), 36f),
                    settings.showRunResults ? "No operations are in this run snapshot." :
                    "No eligible uploads or published avatar deletions are available.", EditorStyles.wordWrappedMiniLabel);
                return;
            }
            Rect editorScreenRect = GUIUtility.GUIToScreenRect(new Rect(0f, 0f, position.width, position.height));
            float[] rowHeights = rows.Select(row => PublishRowHeight(row, nameWidth)).ToArray();
            float[] rowOffsets = PrototypeLayout.PublishRowOffsets(rowHeights);
            float contentHeight = PrototypeLayout.PublishOffsetHeight(rowOffsets);
            tableScrollY = Mathf.Clamp(tableScrollY, 0f, Mathf.Max(0f, contentHeight - viewport.height));
            if (publishErrorNeedsScroll)
            {
                int errorRow = rows.FindIndex(IsCurrentErrorRow);
                if (errorRow >= 0)
                {
                    float top = PrototypeLayout.PublishRowTopFromOffsets(rowOffsets, errorRow);
                    tableScrollY = Mathf.Clamp(top - Mathf.Max(0f, (viewport.height - rowHeights[errorRow]) * .5f),
                        0f, Mathf.Max(0f, contentHeight - viewport.height));
                }
                publishErrorNeedsScroll = false;
            }
            HandlePublishFollow(viewport, rows, rowHeights, rowOffsets, contentHeight);
            var scroll = GUI.BeginScrollView(viewport, new Vector2(0f, tableScrollY), new Rect(0f, 0f, contentWidth, contentHeight));
            tableScrollY = scroll.y;
            Vector2Int visible = PrototypeLayout.VisiblePublishRowsFromOffsets(tableScrollY, viewport.height, rowOffsets);
            for (int index = visible.x; index < visible.y; index++)
            {
                float y = PrototypeLayout.PublishRowTopFromOffsets(rowOffsets, index);
                DrawPublishRow(new Rect(0f, y, contentWidth, rowHeights[index]), rows[index], index,
                    nameX, nameWidth, infoX, infoWidth, platformX, platformWidth, selectionVisible, editorScreenRect);
            }
            GUI.EndScrollView();
        }

        void DrawPublishRow(Rect rect, PublishMatrixRow row, int index, float nameX, float nameWidth,
            float infoX, float infoWidth, float platformX, float platformWidth, bool selectionVisible, Rect editorScreenRect)
        {
            Color background = EditorGUIUtility.isProSkin
                ? (index % 2 == 0 ? new Color(.8f, .8f, .8f, .13f) : new Color(.8f, .8f, .8f, .055f))
                : (index % 2 == 0 ? new Color(.12f, .24f, .38f, .10f) : new Color(.12f, .24f, .38f, .035f));
            if (row.isDeletion)
                background = EditorGUIUtility.isProSkin
                    ? new Color(.75f, .16f, .13f, row.deletion.selected ? .18f : .09f)
                    : new Color(.72f, .13f, .10f, row.deletion.selected ? .14f : .065f);
            EditorGUI.DrawRect(rect, background);
            if (row.isDeletion)
                EditorGUI.DrawRect(new Rect(rect.x, rect.y, 3f, rect.height),
                    EditorGUIUtility.isProSkin ? new Color(.84f, .28f, .24f, .75f) : new Color(.72f, .13f, .10f, .55f));
            var rowAggregate = row.isDeletion
                ? new PublishSelectionAggregate(row.deletion.selected, row.deletion.selected, false)
                : PublishMatrixProjection.Aggregate(row.platforms.Select(x => x != null && x.selected));
            bool rowSelected = rowAggregate.all;
            string rowControl = "Publish_Row_" + SafeControlPart(row.key);
            if (selectionVisible)
            {
                bool next = DrawPublishCheckbox(new Rect(rect.x + 3f, rect.y + 7f, 20f, 20f), rowSelected, rowAggregate.mixed,
                    rowControl, row.isDeletion ? "Select or clear this avatar deletion" : "Select or clear all three platform uploads for this avatar");
                if (next != rowSelected) SetPublishRow(row, next);
            }

            float nameTop = rect.y + 4f;
            float nameHeight = EditorStyles.wordWrappedLabel.CalcHeight(new GUIContent(row.name ?? "(unnamed)"), nameWidth);
            GUI.Label(new Rect(rect.x + nameX, nameTop, nameWidth, nameHeight), row.name ?? "(unnamed)", EditorStyles.wordWrappedLabel);
            Rect infoRect = new Rect(rect.x + infoX, nameTop, 19f, 19f);
            if (GUI.Button(infoRect, new GUIContent("i", "Show combination and Blueprint IDs"), EditorStyles.miniButton))
            {
                float popupWidth = PublishIdsPopup.WidthForAvailable(position.width);
                Rect anchor = GUIUtility.GUIToScreenRect(infoRect);
                anchor.x = PrototypeLayout.ClampPublishPopupX(anchor.x, editorScreenRect.x, editorScreenRect.width, popupWidth);
                PopupWindow.Show(anchor, new PublishIdsPopup(row.combinationId, row.blueprintId, popupWidth));
            }

            if (row.isDeletion)
            {
                string reason = row.deletion.reason == DeletionReason.Disabled ? "Disabled" : "Combination removed";
                GUI.Label(new Rect(rect.x + nameX, rect.y + nameHeight + 5f, nameWidth + infoWidth, 18f),
                    reason + " · published avatar", EditorStyles.wordWrappedMiniLabel);
                float mergedX = rect.x + platformX + 2f;
                float mergedWidth = platformWidth * 3f - 6f;
                Rect merged = new Rect(mergedX, rect.y + 4f, mergedWidth, rect.height - 8f);
                Color deleteTint = EditorGUIUtility.isProSkin
                    ? new Color(.62f, .12f, .10f, row.deletion.selected ? .24f : .12f)
                    : new Color(.78f, .16f, .12f, row.deletion.selected ? .18f : .085f);
                EditorGUI.DrawRect(merged, deleteTint);
                bool errorCell = IsCurrentDeletionError(row.deletion);
                bool participant = settings.showRunResults && PublishMatrixProjection.IsParticipant(settings, row);
                if (settings.showRunResults && !participant)
                {
                    DrawPublishStatus(new Rect(merged.x + 6f, merged.y + 3f, merged.width - 12f, 20f),
                        "— Not in this run", false, false, true);
                    if (row.deletion.status == DeletionStatus.DeleteFailed)
                    {
                        Color old = GUI.color;
                        GUI.color = new Color(.95f, .30f, .25f, 1f);
                        if (GUI.Button(new Rect(merged.x + 6f, merged.y + 25f, merged.width - 12f, 20f),
                            new GUIContent("! Previous deletion failure · Details", row.deletion.error), EditorStyles.miniButton))
                            OpenDeletionError(row.deletion);
                        GUI.color = old;
                    }
                }
                else if (!settings.showRunResults)
                {
                    GUIContent trash = EditorGUIUtility.IconContent("TreeEditor.Trash", "Delete avatar across all platforms");
                    GUI.Label(new Rect(merged.x + 5f, merged.y + 3f, 18f, 18f), trash);
                    GUI.Label(new Rect(merged.x + 25f, merged.y + 2f, merged.width - 31f, 20f),
                        "Delete avatar · All platforms", EditorStyles.miniLabel);
                    GUI.Label(new Rect(merged.x + 25f, merged.y + 21f, merged.width - 31f, 18f),
                        row.deletion.selected ? "Selected" : "Not selected", EditorStyles.miniLabel);
                    if (row.deletion.status == DeletionStatus.DeleteFailed &&
                        GUI.Button(new Rect(merged.x + 5f, merged.yMax - 20f, Mathf.Max(30f, merged.width - 10f), 18f),
                            new GUIContent("! Delete failed · Details", row.deletion.error), EditorStyles.miniButton))
                        OpenDeletionError(row.deletion);
                }
                else
                {
                    bool failed = row.deletion.status == DeletionStatus.DeleteFailed;
                    bool succeeded = row.deletion.status == DeletionStatus.Deleted;
                    string status = failed ? "! Delete failed · Details" : succeeded ? "✓ Deleted" : DeletionLabel(row.deletion.status);
                    Rect statusRect = new Rect(merged.x + 6f, merged.y + 3f, merged.width - 12f, 20f);
                    if (failed)
                    {
                        Color old = GUI.color;
                        GUI.color = new Color(.95f, .30f, .25f, 1f);
                        if (GUI.Button(statusRect, new GUIContent(status, row.deletion.error), EditorStyles.miniButton))
                            OpenDeletionError(row.deletion);
                        GUI.color = old;
                    }
                    else DrawPublishStatus(statusRect, status, succeeded, false, false);
                    if (row.deletion.status == DeletionStatus.Deleting || row.deletion.status == DeletionStatus.Verifying)
                    {
                        Rect progress = new Rect(merged.x + 6f, merged.yMax - 20f, Mathf.Max(12f, merged.width - 42f), 12f);
                        EditorGUI.ProgressBar(progress, row.deletion.progress, "");
                        GUI.Label(new Rect(progress.xMax + 4f, progress.y - 1f, 34f, 15f), Mathf.RoundToInt(row.deletion.progress * 100f) + "%", EditorStyles.miniLabel);
                    }
                }
                if (errorCell) DrawErrorCellOutline(merged);
            }
            else
            {
                for (int platformIndex = 0; platformIndex < row.platforms.Length; platformIndex++)
                {
                    var state = row.platforms[platformIndex];
                    if (state == null) continue;
                    float x = rect.x + platformX + platformIndex * platformWidth + 3f;
                    float cellWidth = Mathf.Max(1f, platformWidth - 8f);
                    if (selectionVisible)
                    {
                        bool next = DrawPublishCheckbox(new Rect(x, rect.y + 3f, 19f, 18f), state.selected, false,
                            "Publish_Target_" + SafeControlPart(row.combinationId) + "_" + state.platform,
                            "Select upload for " + (row.name ?? "avatar") + " on " + PlatformHeader(state.platform));
                        if (next != state.selected) SetPublishTarget(state, next);
                    }
                    float labelY = rect.y + 5f;
                    bool errorCell = IsCurrentUploadError(row, state.platform);
                    Rect statusRect;
                    if (settings.showRunResults)
                    {
                        bool participant = PublishMatrixProjection.IsPlatformParticipant(settings, state);
                        if (!participant)
                        {
                            statusRect = new Rect(x, labelY + 3f, cellWidth, 20f);
                            EditorGUI.DrawRect(new Rect(x, rect.y + 2f, cellWidth, rect.height - 4f),
                                EditorGUIUtility.isProSkin ? new Color(.3f, .3f, .3f, .12f) : new Color(.2f, .2f, .2f, .055f));
                            DrawPublishStatus(statusRect, "— Not in this run", false, false, true);
                            if (state.build == OperationStatus.BuildFailed || state.upload == OperationStatus.UploadFailed)
                            {
                                statusRect = new Rect(x, labelY + 25f, cellWidth, 19f);
                                Color old = GUI.color;
                                GUI.color = new Color(.95f, .30f, .25f, 1f);
                                if (GUI.Button(statusRect, new GUIContent("! Previous failure", state.error), EditorStyles.miniButton))
                                    OpenUploadError(row, state.platform);
                                GUI.color = old;
                            }
                        }
                        else
                        {
                            string operation = OperationLabel(state);
                            bool failed = state.build == OperationStatus.BuildFailed || state.upload == OperationStatus.UploadFailed;
                            bool succeeded = state.upload == OperationStatus.Uploaded;
                            statusRect = new Rect(x, labelY + 3f, cellWidth, 20f);
                            if (failed)
                            {
                                Color old = GUI.color;
                                GUI.color = new Color(.95f, .30f, .25f, 1f);
                        if (GUI.Button(statusRect, new GUIContent("! " + operation, "Open failure details. " + state.error), EditorStyles.miniButton))
                                    OpenUploadError(row, state.platform);
                                GUI.color = old;
                            }
                    else DrawPublishStatus(statusRect,
                        succeeded ? "✓ Uploaded" : operation == "Canceled" ? "× Canceled" : operation,
                                succeeded, state.upload == OperationStatus.Canceled || state.build == OperationStatus.Canceled, false);
                            if (state.build == OperationStatus.Building || state.upload == OperationStatus.Uploading ||
                                state.upload == OperationStatus.Verifying)
                            {
                                Rect progress = new Rect(x, labelY + 27f, Mathf.Max(12f, cellWidth - 34f), 11f);
                                EditorGUI.ProgressBar(progress, state.progress, "");
                                GUI.Label(new Rect(progress.xMax + 2f, progress.y - 2f, 32f, 15f),
                                    Mathf.RoundToInt(state.progress * 100f) + "%", EditorStyles.miniLabel);
                            }
                        }
                    }
                    else
                    {
                        GUI.Label(new Rect(x + 22f, labelY, Mathf.Max(1f, cellWidth - 22f), 20f),
                            FreshnessLabel(DemoPipeline.Freshness(state)), EditorStyles.miniLabel);
                        statusRect = new Rect(x, labelY + 21f, cellWidth, 20f);
                        if (state.build == OperationStatus.BuildFailed || state.upload == OperationStatus.UploadFailed)
                        {
                            Color old = GUI.color;
                            GUI.color = new Color(.95f, .30f, .25f, 1f);
                            if (GUI.Button(statusRect, new GUIContent("! " + OperationLabel(state),
                                "Open failure details. " + state.error), EditorStyles.miniButton))
                                OpenUploadError(row, state.platform);
                            GUI.color = old;
                        }
                    }
                    if (errorCell) DrawErrorCellOutline(statusRect);
                }
            }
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

        static float PublishRowHeight(PublishMatrixRow row, float nameWidth)
        {
            float nameHeight = EditorStyles.wordWrappedLabel.CalcHeight(new GUIContent(row.name ?? "(unnamed)"), nameWidth);
            float platformHeight = row.isDeletion ? 52f : 68f;
            return PrototypeLayout.PublishRowHeight(nameHeight, PublishRowMinimumHeight, platformHeight);
        }

        static bool DrawPublishCheckbox(Rect rect, bool value, bool mixed, string controlName, string tooltip)
        {
            EditorGUI.showMixedValue = mixed;
            GUI.SetNextControlName(controlName);
            bool next = EditorGUI.Toggle(rect, new GUIContent("", tooltip), value, EditorStyles.toggle);
            EditorGUI.showMixedValue = false;
            return next;
        }

        bool RowIsFullySelected(PublishMatrixRow row)
        {
            return row.isDeletion ? row.deletion.selected : row.platforms.Length > 0 && row.platforms.All(x => x != null && x.selected);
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
                if (GUILayout.Button("Reset recommendations", EditorStyles.toolbarButton, GUILayout.Width(150))) ResetPublishRecommendations();
                string armedFailure = ArmedPublishFailureLabel();
                float failureButtonWidth = armedFailure == "Failure tests" ? 112f : 188f;
                if (GUILayout.Button(new GUIContent(armedFailure,
                    "Failure injection is simulation-only and applies to the next matching run."),
                    EditorStyles.toolbarButton, GUILayout.Width(failureButtonWidth))) PublishFailureMenu();
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(selectedOperations == 0))
                    if (GUILayout.Button("Synchronize (" + selectedOperations + ")", GUILayout.Width(150))) StartPublishSimulation();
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
                if (GUILayout.Button(followActiveRows ? "Following" : "Follow rows", EditorStyles.toolbarButton, GUILayout.Width(92))) followActiveRows = true;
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
            PublishDeletionConfirmationWindow.ShowConfirmation(deletionNames, uploadKeys.Count, confirmed =>
            {
                if (confirmed && !DemoPipeline.HasWork(settings))
                    QueuePublishSimulation(uploadKeys, deletionKeys, rowKeys);
            });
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

        void HandlePublishFollow(Rect viewport, List<PublishMatrixRow> rows, float[] heights, float[] offsets, float contentHeight)
        {
            Event current = Event.current;
            bool inside = viewport.Contains(current.mousePosition);
            if (inside && (current.type == EventType.ScrollWheel ||
                (current.type == EventType.MouseDown || current.type == EventType.MouseDrag) && current.mousePosition.x >= viewport.xMax - 18f))
                followActiveRows = false;
            if (!followActiveRows || !settings.showRunResults) return;
            for (int index = 0; index < rows.Count; index++)
            {
                var row = rows[index];
                if (!PublishMatrixProjection.IsParticipant(settings, row)) continue;
                bool active = row.isDeletion
                    ? row.deletion.status == DeletionStatus.Queued || row.deletion.status == DeletionStatus.Deleting || row.deletion.status == DeletionStatus.Verifying
                    : row.platforms.Any(x => x != null && (x.build == OperationStatus.Queued || x.build == OperationStatus.Building ||
                        x.build == OperationStatus.Built || x.upload == OperationStatus.Queued || x.upload == OperationStatus.Uploading || x.upload == OperationStatus.Verifying));
                if (!active) continue;
                float rowTop = PrototypeLayout.PublishRowTopFromOffsets(offsets, index);
                if (rowTop < tableScrollY || rowTop + heights[index] > tableScrollY + viewport.height)
                    tableScrollY = Mathf.Clamp(rowTop - Mathf.Max(0f, viewport.height - heights[index]), 0f, Mathf.Max(0f, contentHeight - viewport.height));
                return;
            }
        }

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

        void DrawPublishErrorPane(Rect pane)
        {
            GUI.Box(pane, GUIContent.none, EditorStyles.helpBox);
            Rect content = new Rect(pane.x + 8f, pane.y + 4f, Mathf.Max(1f, pane.width - 16f), Mathf.Max(1f, pane.height - 8f));
            Rect header = new Rect(content.x, content.y, content.width, 22f);
            var errors = BuildPublishErrors();
            int currentIndex = FindCurrentPublishError(errors);
            float closeWidth = 24f;
            float navWidth = 50f;
            float countWidth = 56f;
            float right = header.xMax;
            Rect closeRect = new Rect(right - closeWidth, header.y, closeWidth, 20f);
            Rect nextRect = new Rect(closeRect.x - navWidth - 3f, header.y, navWidth, 20f);
            Rect previousRect = new Rect(nextRect.x - navWidth - 3f, header.y, navWidth, 20f);
            Rect countRect = new Rect(previousRect.x - countWidth - 4f, header.y + 2f, countWidth, 17f);
            GUI.Label(new Rect(header.x, header.y + 1f, Mathf.Max(80f, countRect.x - header.x - 8f), 20f),
                "Error details · SIMULATION", EditorStyles.boldLabel);
            GUI.Label(countRect, errors.Count == 0 ? "0 / 0" : (currentIndex + 1) + " / " + errors.Count,
                EditorStyles.miniLabel);
            using (new EditorGUI.DisabledScope(!PublishMatrixProjection.CanNavigateErrors(errors.Count)))
            {
                if (GUI.Button(previousRect, new GUIContent("Previous", "Previous failed operation"))) NavigatePublishError(-1);
                if (GUI.Button(nextRect, new GUIContent("Next", "Next failed operation"))) NavigatePublishError(1);
            }
            if (GUI.Button(closeRect, new GUIContent("×", "Close error details"), EditorStyles.miniButton))
            {
                settings.errorCombinationId = "";
                settings.errorBlueprintId = "";
                settings.errorIsDeletion = false;
                publishErrorNeedsScroll = false;
                Save("Close simulated error details");
                return;
            }

            Rect body = new Rect(content.x, header.yMax + 2f, content.width,
                Mathf.Max(1f, content.yMax - header.yMax - 2f));
            float contentWidth = Mathf.Max(1f, body.width - 18f);
            float measuredHeight = ErrorBodyHeight(contentWidth);
            errorDetailScroll = GUI.BeginScrollView(body, errorDetailScroll,
                new Rect(0f, 0f, contentWidth, Mathf.Max(body.height, measuredHeight)), false, false);
            DrawPublishErrorBody(new Rect(0f, 0f, contentWidth, measuredHeight));
            GUI.EndScrollView();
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

        float ErrorBodyHeight(float width)
        {
            PublishErrorDetails details = GetPublishErrorDetails();
            float y = 0f;
            y += ErrorLabelHeight(details.title + " · " + details.platform, EditorStyles.boldLabel, width) + 3f;
            y += ErrorLabelHeight("Failed stage: " + details.stage + " · attempt " + details.attempt,
                EditorStyles.wordWrappedMiniLabel, width) + 3f;
            y += ErrorLabelHeight(details.message, EditorStyles.wordWrappedLabel, width) + 5f;
            y += ErrorLabelHeight("Related target: " + details.targetName, EditorStyles.wordWrappedMiniLabel, width) + 2f;
            if (details.target) y += 23f;
            y += 22f;
            if (showRawLog)
            {
                float logHeight = RawLogHeight(details.rawLog, width);
                y += logHeight + 27f;
            }
            y += ErrorLabelHeight("Retry queues only failed or unfinished operations in the confirmed run snapshot. " +
                "Successful operations are not replayed.", EditorStyles.wordWrappedMiniLabel, width) + 2f;
            return Mathf.Max(1f, y + 4f);
        }

        static float ErrorLabelHeight(string text, GUIStyle style, float width)
        {
            return Mathf.Max(EditorGUIUtility.singleLineHeight, style.CalcHeight(new GUIContent(text ?? ""), Mathf.Max(1f, width)));
        }

        static float RawLogHeight(string rawLog, float width)
        {
            float textWidth = Mathf.Max(1f, width - 8f);
            return Mathf.Max(52f, EditorStyles.wordWrappedLabel.CalcHeight(new GUIContent(rawLog ?? ""), textWidth) + 8f);
        }

        void DrawPublishErrorBody(Rect content)
        {
            PublishErrorDetails details = GetPublishErrorDetails();
            float y = 0f;
            DrawErrorLabel(content, ref y, details.title + " · " + details.platform, EditorStyles.boldLabel, 3f);
            DrawErrorLabel(content, ref y, "Failed stage: " + details.stage + " · attempt " + details.attempt,
                EditorStyles.wordWrappedMiniLabel, 3f);
            DrawErrorLabel(content, ref y, details.message, EditorStyles.wordWrappedLabel, 5f);
            DrawErrorLabel(content, ref y, "Related target: " + details.targetName, EditorStyles.wordWrappedMiniLabel, 2f);
            if (details.target && GUI.Button(new Rect(content.x, y, Mathf.Min(220f, content.width), 21f),
                "Select related source object"))
                Selection.activeGameObject = details.target;
            if (details.target) y += 23f;

            Rect foldoutRect = new Rect(content.x, y, content.width, 20f);
            showRawLog = EditorGUI.Foldout(foldoutRect, showRawLog, "Raw log", true);
            y += 22f;
            if (showRawLog)
            {
                float logHeight = RawLogHeight(details.rawLog, content.width);
                Rect logRect = new Rect(content.x, y, content.width, logHeight);
                GUI.Box(logRect, GUIContent.none, EditorStyles.textArea);
                EditorGUI.SelectableLabel(new Rect(logRect.x + 4f, logRect.y + 4f,
                    Mathf.Max(1f, logRect.width - 8f), Mathf.Max(1f, logRect.height - 8f)),
                    details.rawLog, EditorStyles.wordWrappedLabel);
                y += logHeight + 3f;
                if (GUI.Button(new Rect(content.x, y, 110f, 21f), "Copy raw log"))
                    EditorGUIUtility.systemCopyBuffer = details.rawLog ?? "";
                y += 24f;
            }
            DrawErrorLabel(content, ref y,
                "Retry queues only failed or unfinished operations in the confirmed run snapshot. Successful operations are not replayed.",
                EditorStyles.wordWrappedMiniLabel, 2f);
        }

        static void DrawErrorLabel(Rect content, ref float y, string text, GUIStyle style, float spacing)
        {
            float height = ErrorLabelHeight(text, style, content.width);
            GUI.Label(new Rect(content.x, y, content.width, height), text ?? "", style);
            y += height + spacing;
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

        static void DrawErrorCellOutline(Rect rect)
        {
            Color tint = new Color(1f, .65f, .2f, .9f);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, rect.width, 2f), tint);
            EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - 2f, rect.width, 2f), tint);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, 2f, rect.height), tint);
            EditorGUI.DrawRect(new Rect(rect.xMax - 2f, rect.y, 2f, rect.height), tint);
        }

        bool IsCurrentUploadError(PublishMatrixRow row, UploadPlatform platform) =>
            !settings.errorIsDeletion && settings.errorCombinationId == row.combinationId &&
            settings.errorBlueprintId == row.blueprintId && settings.errorPlatform == platform;

        bool IsCurrentDeletionError(DeletionRecord deletion) =>
            settings.errorIsDeletion && settings.errorCombinationId == deletion.combinationId && settings.errorBlueprintId == deletion.blueprintId;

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
