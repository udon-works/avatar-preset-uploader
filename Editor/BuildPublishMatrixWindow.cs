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
        const float PublishFooterHeight = 58f;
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

            PrototypeLayout.DrawPublishFrame(PublishFooterHeight,
                () => DrawPublishHeader(rows, pending, avatarCount, uploadCount, deletionCount),
                () => DrawPublishTable(rows),
                () => DrawPublishFooter(operationCount));
        }

        void DrawPublishHeader(List<PublishMatrixRow> rows, int pending, int avatars, int uploads, int deletions)
        {
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label("Build & Publish · SIMULATED", EditorStyles.boldLabel);
            GUILayout.FlexibleSpace();
            GUILayout.Label("Avatars " + avatars + "   Uploads " + uploads + "   Deletions " + deletions, EditorStyles.miniLabel);
            EditorGUILayout.EndHorizontal();
            if (settings.showRunResults)
            {
                var counts = PublishMatrixProjection.GetRunSummary(settings);
                GUILayout.Label("Processed " + counts.processed + "/" + counts.total + "   Succeeded " + counts.succeeded +
                    "   Running " + counts.running + "   Failed " + counts.failed + "   Queued " + counts.queued +
                    (counts.canceled > 0 ? "   Canceled " + counts.canceled : ""), EditorStyles.miniLabel);
                if (pending > 0) DrawPendingPublishWarning(pending);
            }
            else if (pending > 0)
            {
                DrawPendingPublishWarning(pending);
            }
            else
            {
                GUILayout.Label("Freshness is separate from operation state. No SDK or network operations are performed.", EditorStyles.miniLabel);
            }
            if (settings.sharedFailurePaused)
                GUILayout.Label("Paused · shared simulated pipeline failure", EditorStyles.boldLabel);
        }

        void DrawPendingPublishWarning(int pending)
        {
            EditorGUILayout.BeginHorizontal();
            GUILayout.Label("Warning: " + pending + " Pending combination(s) are excluded from synchronization and deletion.",
                EditorStyles.wordWrappedMiniLabel, GUILayout.ExpandWidth(true));
            if (GUILayout.Button("Review", EditorStyles.miniButton, GUILayout.Width(68)))
            {
                tab = 1;
                Repaint();
            }
            EditorGUILayout.EndHorizontal();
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
            float nameWidth = Mathf.Clamp(contentWidth * .34f, 126f, 270f);
            float checkWidth = 25f;
            float infoWidth = 22f;
            float nameX = 5f + checkWidth;
            float infoX = nameX + nameWidth + 3f;
            float platformX = infoX + infoWidth + 3f;
            float platformWidth = Mathf.Max(48f, (contentWidth - platformX - 3f) / 3f);
            Rect header = new Rect(area.x, area.y, width, PublishHeaderHeight);
            GUI.Box(header, GUIContent.none, EditorStyles.toolbar);
            bool selectionVisible = !settings.showRunResults && !DemoPipeline.HasWork(settings);
            if (selectionVisible)
            {
                var aggregate = PublishMatrixProjection.AggregateWholeTable(rows);
                bool next = DrawPublishCheckbox(new Rect(header.x + 3f, header.y + 8f, 20f, 20f), aggregate.all, aggregate.mixed,
                    "Publish_All", "Select or clear all platform uploads and deletion candidates");
                if (next != aggregate.all) SetWholeMatrix(next);
                GUI.Label(new Rect(header.x + nameX, header.y + 2f, nameWidth, 18f), "Avatar", EditorStyles.boldLabel);
            }
            else GUI.Label(new Rect(header.x + nameX, header.y + 2f, nameWidth, 18f), "Avatar", EditorStyles.boldLabel);
            for (int index = 0; index < AvatarPresetSettings.AllPlatforms.Length; index++)
            {
                float x = header.x + platformX + index * platformWidth;
                GUI.Label(new Rect(x + 4f, header.y + 1f, platformWidth - 8f, 18f), PlatformHeader(AvatarPresetSettings.AllPlatforms[index]), EditorStyles.boldLabel);
                if (selectionVisible)
                {
                    UploadPlatform platform = AvatarPresetSettings.AllPlatforms[index];
                    var states = rows.Where(x => !x.isDeletion).Select(x => x.platforms[index]).Where(x => x != null).ToList();
                    var aggregate = PublishMatrixProjection.Aggregate(states.Select(state => state.selected));
                    bool next = DrawPublishCheckbox(new Rect(x + 4f, header.y + 19f, 19f, 17f), aggregate.all, aggregate.mixed,
                        "Publish_Column_" + platform, "Select or clear uploads for " + PlatformHeader(platform));
                    if (next != aggregate.all) SetPublishColumn(platform, next);
                }
            }

            Rect viewport = new Rect(area.x, header.yMax, area.width, Mathf.Max(1f, area.height - header.height));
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
                    nameX, nameWidth, infoX, infoWidth, platformX, platformWidth, selectionVisible);
            }
            GUI.EndScrollView();
        }

        void DrawPublishRow(Rect rect, PublishMatrixRow row, int index, float nameX, float nameWidth,
            float infoX, float infoWidth, float platformX, float platformWidth, bool selectionVisible)
        {
            bool participant = settings.showRunResults && PublishMatrixProjection.IsParticipant(settings, row);
            Color previousGuiColor = GUI.color;
            Color background = index % 2 == 0
                ? new Color(.2f, .2f, .2f, .18f)
                : new Color(.2f, .2f, .2f, .08f);
            if (row.isDeletion) background = new Color(.58f, .18f, .16f, .13f);
            if (settings.showRunResults && !participant) background.a *= .45f;
            EditorGUI.DrawRect(rect, background);
            if (settings.showRunResults && !participant) GUI.color = new Color(GUI.color.r, GUI.color.g, GUI.color.b, .52f);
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
                PopupWindow.Show(GUIUtility.GUIToScreenRect(infoRect), new PublishIdsPopup(row.combinationId, row.blueprintId));

            if (row.isDeletion)
            {
                string reason = row.deletion.reason == DeletionReason.Disabled ? "Disabled" : "Combination removed";
                GUI.Label(new Rect(rect.x + nameX, rect.y + nameHeight + 5f, nameWidth + infoWidth, 18f),
                    reason + " · published avatar", EditorStyles.wordWrappedMiniLabel);
                float mergedX = rect.x + platformX + 2f;
                float mergedWidth = platformWidth * 3f - 6f;
                Rect merged = new Rect(mergedX, rect.y + 4f, mergedWidth, rect.height - 8f);
                Color deleteTint = EditorGUIUtility.isProSkin ? new Color(.45f, .18f, .16f, .18f) : new Color(.75f, .25f, .22f, .10f);
                EditorGUI.DrawRect(merged, deleteTint);
                bool errorCell = IsCurrentDeletionError(row.deletion);
                string status = DeletionLabel(row.deletion.status);
                string tooltip = row.deletion.error;
                if (row.deletion.status == DeletionStatus.DeleteFailed && GUI.Button(merged, new GUIContent(status + " · SIMULATED", tooltip), EditorStyles.miniButton))
                    OpenDeletionError(row.deletion);
                else
                {
                    GUI.Label(new Rect(merged.x + 6f, merged.y + 3f, merged.width - 12f, 19f), status + " · SIMULATED", EditorStyles.miniLabel);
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
                    float labelY = rect.y + (selectionVisible ? 22f : 5f);
                    string operation = OperationLabel(state);
                    bool errorCell = IsCurrentUploadError(row, state.platform);
                    Rect statusRect = new Rect(x, labelY, cellWidth, 18f);
                    if (state.build == OperationStatus.BuildFailed || state.upload == OperationStatus.UploadFailed)
                    {
                        if (GUI.Button(statusRect, new GUIContent(operation + " · DEMO", state.error), EditorStyles.miniButton))
                            OpenUploadError(row, state.platform);
                    }
                    else GUI.Label(statusRect, new GUIContent(operation + " · DEMO", operation + " simulation state"), EditorStyles.miniLabel);
                    string freshness = FreshnessLabel(DemoPipeline.Freshness(state));
                    GUI.Label(new Rect(x, labelY + 16f, cellWidth, 16f), freshness, EditorStyles.miniLabel);
                    if (errorCell) DrawErrorCellOutline(statusRect);
                    if (state.build == OperationStatus.Building || state.upload == OperationStatus.Uploading)
                    {
                        Rect progress = new Rect(x, labelY + 31f, Mathf.Max(12f, cellWidth - 36f), 11f);
                        EditorGUI.ProgressBar(progress, state.progress, "");
                        GUI.Label(new Rect(progress.xMax + 2f, progress.y - 2f, 34f, 15f), Mathf.RoundToInt(state.progress * 100f) + "%", EditorStyles.miniLabel);
                    }
                }
            }
            GUI.color = previousGuiColor;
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
            if (settings.showRunResults)
            {
                using (new EditorGUI.DisabledScope(DemoPipeline.HasWork(settings)))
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
                using (new EditorGUI.DisabledScope(DemoPipeline.HasWork(settings) || retryable == 0))
                    if (GUILayout.Button("Retry failed / unfinished (" + retryable + ")", GUILayout.Width(206))) StartPublishSimulation(true);
                if (GUILayout.Button(followActiveRows ? "Following" : "Follow rows", EditorStyles.toolbarButton, GUILayout.Width(92))) followActiveRows = true;
                GUILayout.FlexibleSpace();
                if (settings.sharedFailurePaused && GUILayout.Button("Resume", GUILayout.Width(82)))
                {
                    DemoPipeline.ResumeAfterSharedFailure(settings);
                    Save("Resume shared simulation failure");
                }
                if (DemoPipeline.HasWork(settings) || settings.sharedFailurePaused)
                    if (GUILayout.Button("Cancel", GUILayout.Width(78)))
                    {
                        DemoPipeline.Cancel(settings);
                        Save("Cancel simulated operations");
                    }
            }
            else
            {
                if (GUILayout.Button("Reset recommendations", EditorStyles.toolbarButton, GUILayout.Width(150))) ResetPublishRecommendations();
                if (GUILayout.Button("Failure tests ▾", EditorStyles.toolbarButton, GUILayout.Width(102))) PublishFailureMenu();
                GUILayout.FlexibleSpace();
                if (GUILayout.Button(followActiveRows ? "Following" : "Follow rows", EditorStyles.toolbarButton, GUILayout.Width(92))) followActiveRows = true;
                using (new EditorGUI.DisabledScope(selectedOperations == 0))
                    if (GUILayout.Button("Synchronize · DEMO", GUILayout.Width(150))) StartPublishSimulation();
            }
            EditorGUILayout.EndHorizontal();
        }

        void StartPublishSimulation(bool retryOnly = false)
        {
            if (DemoPipeline.HasWork(settings)) return;
            if (!retryOnly)
            {
                var rows = PublishMatrixProjection.BuildSelectionRows(settings);
                var uploadStates = rows.Where(x => !x.isDeletion).SelectMany(x => x.platforms).Where(x => x != null && x.selected).ToList();
                var deletionRows = rows.Where(x => x.isDeletion && x.deletion.selected).ToList();
                if (uploadStates.Count + deletionRows.Count == 0) return;
                if (deletionRows.Count > 0 && !EditorUtility.DisplayDialog("Confirm avatar deletions · SIMULATED",
                    "This synchronization includes " + deletionRows.Count + " avatar-wide deletion(s) and " + uploadStates.Count +
                    " upload(s). Cancel leaves every operation untouched. No remote avatar operation will occur.",
                    "Synchronize selected operations", "Cancel")) return;

                settings.runPlatformKeys = uploadStates.Select(DemoPipeline.RunPlatformKey).Distinct(StringComparer.Ordinal).ToList();
                settings.runDeletionKeys = deletionRows.Select(x => AvatarPresetSettings.DeletionKey(x.combinationId, x.blueprintId)).ToList();
                settings.runRowKeys = rows.Select(x => x.key).ToList();
                settings.showRunResults = true;
                foreach (var combination in settings.combinations.Where(x => x.wasPresent && x.decision == CombinationDecision.Enabled))
                    DemoPipeline.Queue(settings, combination, true, false,
                        new HashSet<string>(settings.runPlatformKeys, StringComparer.Ordinal));
                DemoPipeline.QueueDeletion(settings, settings.runDeletionKeys);
                InjectPublishFailure(settings.runPlatformKeys, settings.runDeletionKeys);
            }
            else
            {
                var allowed = new HashSet<string>(settings.runPlatformKeys, StringComparer.Ordinal);
                foreach (var combination in settings.combinations.Where(x => x.wasPresent && x.decision == CombinationDecision.Enabled))
                    DemoPipeline.Queue(settings, combination, false, true, allowed);
                DemoPipeline.QueueDeletion(settings, settings.runDeletionKeys, true);
                InjectPublishFailure(settings.runPlatformKeys, settings.runDeletionKeys);
            }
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
            return "Not started";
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
                case DeletionStatus.Canceled: return "Canceled";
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
            Rect content = new Rect(pane.x + 8f, pane.y + 4f, pane.width - 16f, pane.height - 8f);
            Rect header = new Rect(content.x, content.y, content.width, 22f);
            GUI.Label(new Rect(header.x, header.y, header.width * .52f, 20f), "Error details · SIMULATED", EditorStyles.boldLabel);
            if (GUI.Button(new Rect(header.xMax - 180f, header.y, 70f, 20f), "Previous")) NavigatePublishError(-1);
            if (GUI.Button(new Rect(header.xMax - 106f, header.y, 70f, 20f), "Next")) NavigatePublishError(1);
            if (GUI.Button(new Rect(header.xMax - 30f, header.y, 24f, 20f), "Close", EditorStyles.miniButton))
            {
                settings.errorCombinationId = "";
                settings.errorBlueprintId = "";
                settings.errorIsDeletion = false;
                publishErrorNeedsScroll = false;
                Save("Close simulated error details");
                return;
            }
            Rect body = new Rect(content.x, header.yMax + 2f, content.width, Mathf.Max(1f, content.yMax - header.yMax - 24f));
            errorDetailScroll = GUI.BeginScrollView(body, errorDetailScroll,
                new Rect(0f, 0f, Mathf.Max(1f, body.width - 16f), ErrorBodyHeight()));
            GUILayout.BeginArea(new Rect(0f, 0f, Mathf.Max(1f, body.width - 16f), ErrorBodyHeight()));
            DrawPublishErrorBody(body.width - 16f);
            GUILayout.EndArea();
            GUI.EndScrollView();
        }

        float ErrorBodyHeight()
        {
            return 250f;
        }

        void DrawPublishErrorBody(float width)
        {
            var deletion = settings.errorIsDeletion ? settings.FindDeletion(settings.errorCombinationId, settings.errorBlueprintId) : null;
            if (settings.errorIsDeletion)
            {
                GUILayout.Label((deletion?.historicalName ?? settings.errorCombinationId) + " · avatar-wide deletion", EditorStyles.boldLabel);
                GUILayout.Label("Failed stage: Delete · attempt " + (deletion?.attemptId ?? "unavailable"), EditorStyles.miniLabel);
                GUILayout.Label(deletion?.error ?? "Deletion details are unavailable.", EditorStyles.wordWrappedLabel, GUILayout.Width(width));
                DrawRelatedTarget(null);
                DrawRawLog(deletion?.rawLog ?? "");
            }
            else
            {
                var state = settings.FindPlatform(settings.errorCombinationId, settings.errorPlatform);
                var combination = settings.FindCombination(settings.errorCombinationId);
                GUILayout.Label((settings.DisplayName(combination) ?? settings.errorCombinationId) + " · " + PlatformHeader(settings.errorPlatform), EditorStyles.boldLabel);
                GUILayout.Label("Failed stage: " + (state != null && state.build == OperationStatus.BuildFailed ? "Build" : "Upload") +
                    " · attempt " + (state?.attemptId ?? "unavailable"), EditorStyles.miniLabel);
                GUILayout.Label(state?.error ?? "Operation details are unavailable.", EditorStyles.wordWrappedLabel, GUILayout.Width(width));
                DrawRelatedTarget(state);
                DrawRawLog(state?.rawLog ?? "");
            }
            GUILayout.Label("Retry queues only failed or unfinished operations in the confirmed run snapshot. Successful operations are not replayed.",
                EditorStyles.wordWrappedMiniLabel, GUILayout.Width(width));
        }

        void DrawRelatedTarget(PlatformRecord state)
        {
            string targetId = state == null ? "" : state.errorTargetId;
            var related = AvatarPresetSettings.Resolve(targetId);
            GUILayout.Label("Related target: " + (related ? related.name : "not identifiable in demo"), EditorStyles.miniLabel);
            using (new EditorGUI.DisabledScope(!related))
                if (GUILayout.Button("Select related source object", GUILayout.Width(190f))) Selection.activeGameObject = related;
        }

        void DrawRawLog(string rawLog)
        {
            bool wasShown = showRawLog;
            showRawLog = EditorGUILayout.Foldout(wasShown, "Raw log", true);
            if (wasShown)
            {
                EditorGUILayout.TextArea(rawLog, GUILayout.MinHeight(36f));
                if (GUILayout.Button("Copy raw log", GUILayout.Width(110f))) EditorGUIUtility.systemCopyBuffer = rawLog;
            }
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
            !settings.errorIsDeletion && settings.errorCombinationId == row.combinationId && settings.errorPlatform == platform;

        bool IsCurrentDeletionError(DeletionRecord deletion) =>
            settings.errorIsDeletion && settings.errorCombinationId == deletion.combinationId && settings.errorBlueprintId == deletion.blueprintId;

        void NavigatePublishError(int direction)
        {
            var errors = new List<(bool deletion, string combinationId, UploadPlatform platform, string blueprintId)>();
            var rows = settings.showRunResults ? PublishMatrixProjection.BuildRunRows(settings) : PublishMatrixProjection.BuildSelectionRows(settings);
            foreach (var row in rows)
            {
                if (row.isDeletion && row.deletion.status == DeletionStatus.DeleteFailed)
                    errors.Add((true, row.combinationId, UploadPlatform.Windows, row.blueprintId));
                else if (!row.isDeletion)
                    foreach (var state in row.platforms.Where(x => x != null && (x.build == OperationStatus.BuildFailed || x.upload == OperationStatus.UploadFailed)))
                        errors.Add((false, state.combinationId, state.platform, row.blueprintId));
            }
            if (errors.Count == 0) return;
            int at = errors.FindIndex(x => x.deletion == settings.errorIsDeletion && x.combinationId == settings.errorCombinationId &&
                (x.deletion || x.platform == settings.errorPlatform));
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
                : !row.isDeletion && row.combinationId == settings.errorCombinationId &&
                    row.platforms.Any(x => x != null && x.platform == settings.errorPlatform);
        }
    }

    sealed class PublishIdsPopup : PopupWindowContent
    {
        readonly string combinationId;
        readonly string blueprintId;

        internal PublishIdsPopup(string combinationId, string blueprintId)
        {
            this.combinationId = combinationId ?? "";
            this.blueprintId = blueprintId ?? "";
        }

        public override Vector2 GetWindowSize() => new Vector2(360f, 110f);

        public override void OnGUI(Rect rect)
        {
            GUILayout.Label("Identity · SIMULATED", EditorStyles.boldLabel);
            GUILayout.Label("Combination ID", EditorStyles.miniLabel);
            EditorGUILayout.SelectableLabel(combinationId, EditorStyles.textField, GUILayout.Height(19f));
            GUILayout.Label("Blueprint ID", EditorStyles.miniLabel);
            EditorGUILayout.SelectableLabel(string.IsNullOrEmpty(blueprintId) ? "Not assigned" : blueprintId,
                EditorStyles.textField, GUILayout.Height(19f));
        }
    }
}
