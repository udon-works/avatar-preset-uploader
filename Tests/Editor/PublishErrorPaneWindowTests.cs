using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace UdonWorks.AvatarPresetUploader.Tests
{
    public sealed class PublishErrorPaneWindowTests
    {
        [UnityTest]
        public IEnumerator RealWindowOpensNavigatesAndClosesVisibleErrorDetails()
        {
            yield return RunWindowCase(620f, 440f, false);
            yield return RunWindowCase(900f, 700f, false);
            yield return RunWindowCase(620f, 440f, true);
            yield return RunWindowCase(900f, 700f, true);
        }

        static IEnumerator RunWindowCase(float width, float height, bool runResults)
        {
            AvatarPresetSettings settings = CreateSettings(runResults);
            AvatarPresetUploaderWindow window = null;
            var layoutErrors = new List<string>();
            Application.LogCallback onLog = CaptureLayoutErrors(layoutErrors);

            AvatarPresetUploaderWindow.SettingsFactoryOverrideForTests = () => settings;
            Application.logMessageReceived += onLog;
            try
            {
                window = ScriptableObject.CreateInstance<AvatarPresetUploaderWindow>();
                typeof(AvatarPresetUploaderWindow).GetField("tab",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(window, 2);
                window.position = new Rect(100f, 100f, width, height);
                window.ShowUtility();
                window.Focus();
                window.position = new Rect(100f, 100f, width, height);

                yield return Render(window);
                Rect buildFailure = FailureButtonRect(window,
                    PublishMatrixProjection.UploadRowKey("build", "bp-build"), UploadPlatform.Windows);
                Rect uploadFailure = FailureButtonRect(window,
                    PublishMatrixProjection.UploadRowKey("upload", "bp-upload"), UploadPlatform.Android);
                Rect deletionFailure = FailureButtonRect(window,
                    PublishMatrixProjection.DeletionRowKey("deleted", "bp-delete"), null);
                Assert.That(buildFailure.width, Is.GreaterThan(0f));
                Assert.That(uploadFailure.width, Is.GreaterThan(0f));
                Assert.That(deletionFailure.width, Is.GreaterThan(0f));
                yield return Click(window, buildFailure);
                yield return Render(window);

                Assert.That(settings.errorCombinationId, Is.EqualTo("build"), "Clicking Build failed opens its details.");
                AssertPaneLayout(window, width);
                Assert.That(window.PublishErrorRenderedTextForTests, Does.Contain("Build avatar"));
                Assert.That(window.PublishErrorRenderedTextForTests, Does.Contain("Build"));
                Assert.That(window.PublishErrorRenderedTextForTests, Does.Contain("build failure message"));

                float startingPaneHeight = settings.errorDetailHeight;
                yield return Drag(window, window.PublishErrorDividerRectForTests, 12f);
                yield return Render(window);
                Assert.That(settings.errorDetailHeight, Is.LessThan(startingPaneHeight),
                    "Dragging the native splitter resizes the pane while preserving its saved height.");
                AssertPaneLayout(window, width);

                yield return Click(window, window.PublishErrorNextRectForTests);
                yield return Render(window);
                Assert.That(settings.errorCombinationId, Is.EqualTo("upload"), "Next navigates to the upload failure.");
                AssertPaneLayout(window, width);
                Assert.That(window.PublishErrorRenderedTextForTests, Does.Contain("Upload failure message"));

                yield return Click(window, window.PublishErrorNextRectForTests);
                yield return Render(window);
                Assert.That(settings.errorIsDeletion, Is.True, "Next reaches the avatar-wide deletion failure.");
                Assert.That(settings.errorCombinationId, Is.EqualTo("deleted"));
                AssertPaneLayout(window, width);
                Assert.That(window.PublishErrorRenderedTextForTests, Does.Contain("Delete avatar"));
                Assert.That(window.PublishErrorRenderedTextForTests, Does.Contain("Delete"));
                Assert.That(window.PublishErrorRenderedTextForTests, Does.Contain("delete failure message"));

                yield return Click(window, window.PublishErrorPreviousRectForTests);
                yield return Render(window);
                Assert.That(settings.errorCombinationId, Is.EqualTo("upload"), "Previous returns to the preceding failure.");

                yield return Click(window, window.PublishErrorCloseRectForTests);
                yield return Render(window);
                Assert.That(settings.errorCombinationId, Is.Empty, "Close clears the selected error and closes the pane.");
                Assert.That(window.PublishErrorPaneRectForTests, Is.EqualTo(Rect.zero));

                yield return Click(window, FailureButtonRect(window,
                    PublishMatrixProjection.DeletionRowKey("deleted", "bp-delete"), null));
                yield return Render(window);
                Assert.That(settings.errorIsDeletion, Is.True, "Clicking Delete failed opens deletion details directly.");
                Assert.That(settings.errorCombinationId, Is.EqualTo("deleted"));
                AssertPaneLayout(window, width);

                yield return Click(window, window.PublishErrorCloseRectForTests);
                yield return Render(window);
                Assert.That(settings.errorCombinationId, Is.Empty);
                Assert.That(layoutErrors, Is.Empty, string.Join("\n", layoutErrors.ToArray()));
            }
            finally
            {
                Application.logMessageReceived -= onLog;
                AvatarPresetUploaderWindow.SettingsFactoryOverrideForTests = null;
                if (window)
                {
                    window.Close();
                    UnityEngine.Object.DestroyImmediate(window);
                }
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        [UnityTest]
        public IEnumerator ExpandedLongRawLogAndCopyControlUseIndependentScrollableBody()
        {
            AvatarPresetSettings settings = CreateSettings(false);
            settings.errorCombinationId = "build";
            settings.errorBlueprintId = "bp-build";
            settings.errorPlatform = UploadPlatform.Windows;
            AvatarPresetUploaderWindow window = null;
            var layoutErrors = new List<string>();
            Application.LogCallback onLog = CaptureLayoutErrors(layoutErrors);
            AvatarPresetUploaderWindow.SettingsFactoryOverrideForTests = () => settings;
            Application.logMessageReceived += onLog;
            try
            {
                window = ScriptableObject.CreateInstance<AvatarPresetUploaderWindow>();
                typeof(AvatarPresetUploaderWindow).GetField("tab",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(window, 2);
                window.position = new Rect(100f, 100f, 620f, 440f);
                window.ShowUtility();
                window.Focus();
                window.position = new Rect(100f, 100f, 620f, 440f);

                yield return Render(window);
                AssertPaneLayout(window, 620f);
                yield return Click(window, window.PublishErrorRawFoldoutRectForTests);
                yield return Render(window);

                Assert.That(window.PublishErrorRawLogRectForTests.width, Is.GreaterThan(0f));
                Assert.That(window.PublishErrorRawLogRectForTests.height, Is.GreaterThan(window.PublishErrorScrollRectForTests.height),
                    "A long raw log extends inside the independently scrollable body.");
                Assert.That(window.PublishErrorCopyRectForTests.width, Is.GreaterThan(0f),
                    "Copy raw log remains a laid out control below the expanded log.");
                Assert.That(window.PublishErrorCopyRectForTests.yMin,
                    Is.GreaterThan(window.PublishErrorRawLogRectForTests.yMin));
                Assert.That(layoutErrors, Is.Empty, string.Join("\n", layoutErrors.ToArray()));
            }
            finally
            {
                Application.logMessageReceived -= onLog;
                AvatarPresetUploaderWindow.SettingsFactoryOverrideForTests = null;
                if (window)
                {
                    window.Close();
                    UnityEngine.Object.DestroyImmediate(window);
                }
                UnityEngine.Object.DestroyImmediate(settings);
            }
        }

        static Application.LogCallback CaptureLayoutErrors(List<string> errors)
        {
            return (condition, _, type) =>
            {
                if (type != LogType.Error && type != LogType.Exception) return;
                if (condition.IndexOf("GUILayout", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    condition.IndexOf("Getting control", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    condition.IndexOf("BeginLayoutGroup", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    condition.IndexOf("EndLayoutGroup", StringComparison.OrdinalIgnoreCase) >= 0)
                    errors.Add(condition);
            };
        }

        static Rect FailureButtonRect(AvatarPresetUploaderWindow window, string rowKey, UploadPlatform? platform)
        {
            return window.PublishFailureButtonRectsForTests.Single(button =>
                button.rowKey == rowKey && button.platform == platform).rect;
        }

        static void AssertPaneLayout(AvatarPresetUploaderWindow window, float width)
        {
            Rect table = window.PublishTableRectForTests;
            Rect matrix = window.PublishMatrixRectForTests;
            Rect divider = window.PublishErrorDividerRectForTests;
            Rect pane = window.PublishErrorPaneRectForTests;
            Assert.That(table.width, Is.EqualTo(width).Within(2f));
            Assert.That(matrix.width, Is.GreaterThan(0f));
            Assert.That(matrix.height, Is.GreaterThan(0f));
            Assert.That(pane.width, Is.GreaterThan(0f));
            Assert.That(pane.height, Is.GreaterThan(0f));
            Assert.That(matrix.yMax, Is.LessThanOrEqualTo(pane.yMin + 1f),
                "The native matrix viewport ends before the error pane begins.");
            Assert.That(divider.height, Is.GreaterThan(0f));
            Assert.That(matrix.yMax, Is.LessThanOrEqualTo(divider.yMin + 1f));
            Assert.That(divider.yMax, Is.LessThanOrEqualTo(pane.yMin + 1f));
            Assert.That(pane.xMin, Is.GreaterThanOrEqualTo(table.xMin - 1f));
            Assert.That(pane.xMax, Is.LessThanOrEqualTo(table.xMax + 1f));
            Assert.That(window.PublishErrorCountRectForTests.width, Is.GreaterThan(0f));
            Assert.That(window.PublishErrorCountRectForTests.xMax, Is.LessThanOrEqualTo(pane.xMax + 1f),
                "The error index/count stays inside the pane at narrow width.");
            Assert.That(window.PublishErrorPreviousRectForTests.width, Is.GreaterThan(0f));
            Assert.That(window.PublishErrorNextRectForTests.width, Is.GreaterThan(0f));
            Assert.That(window.PublishErrorPreviousRectForTests.xMax, Is.LessThanOrEqualTo(pane.xMax + 1f));
            Assert.That(window.PublishErrorNextRectForTests.xMax, Is.LessThanOrEqualTo(pane.xMax + 1f));
            Assert.That(window.PublishErrorCloseRectForTests.xMax, Is.LessThanOrEqualTo(pane.xMax + 1f));
            Assert.That(window.PublishErrorScrollRectForTests.width, Is.GreaterThan(0f));
            Assert.That(window.PublishErrorScrollRectForTests.height, Is.GreaterThan(0f));
            Assert.That(window.PublishErrorScrollRectForTests.xMin, Is.GreaterThanOrEqualTo(pane.xMin - 1f));
            Assert.That(window.PublishErrorScrollRectForTests.xMax, Is.LessThanOrEqualTo(pane.xMax + 1f));
            Assert.That(window.PublishErrorScrollRectForTests.yMin, Is.GreaterThanOrEqualTo(pane.yMin - 1f));
            Assert.That(window.PublishErrorScrollRectForTests.yMax, Is.LessThanOrEqualTo(pane.yMax + 1f));
            Assert.That(window.PublishErrorTitleRectForTests.height, Is.GreaterThan(0f));
            Assert.That(window.PublishErrorTitleRectForTests.yMin, Is.GreaterThanOrEqualTo(window.PublishErrorScrollRectForTests.yMin - 1f));
            Assert.That(window.PublishErrorStageRectForTests.height, Is.GreaterThan(0f));
            Assert.That(window.PublishErrorMessageRectForTests.height, Is.GreaterThan(0f));
            Assert.That(window.PublishErrorMessageRectForTests.yMax, Is.LessThanOrEqualTo(window.PublishErrorScrollRectForTests.yMax + 1f));
            Assert.That(window.PublishErrorTargetRectForTests.height, Is.GreaterThan(0f));
            Assert.That(window.PublishErrorRetryRectForTests.height, Is.GreaterThan(0f));
        }

        static AvatarPresetSettings CreateSettings(bool runResults)
        {
            var settings = ScriptableObject.CreateInstance<AvatarPresetSettings>();
            var buildCombination = new CombinationRecord
            {
                id = "build",
                blueprintId = "bp-build",
                nameOverride = "Build avatar",
                wasPresent = true,
                decision = CombinationDecision.Enabled
            };
            var uploadCombination = new CombinationRecord
            {
                id = "upload",
                blueprintId = "bp-upload",
                nameOverride = "Upload avatar",
                wasPresent = true,
                decision = CombinationDecision.Enabled
            };
            var build = new PlatformRecord
            {
                combinationId = "build",
                platform = UploadPlatform.Windows,
                build = OperationStatus.BuildFailed,
                error = "build failure message",
                rawLog = LongRawLog(),
                attemptId = "build-attempt"
            };
            var upload = new PlatformRecord
            {
                combinationId = "upload",
                platform = UploadPlatform.Android,
                build = OperationStatus.Built,
                upload = OperationStatus.UploadFailed,
                error = "Upload failure message",
                rawLog = "upload raw log",
                attemptId = "upload-attempt"
            };
            var deletion = new DeletionRecord
            {
                combinationId = "deleted",
                blueprintId = "bp-delete",
                historicalName = "Delete avatar",
                reason = DeletionReason.Disabled,
                status = DeletionStatus.DeleteFailed,
                error = "delete failure message",
                rawLog = "delete raw log",
                attemptId = "delete-attempt"
            };
            settings.combinations.Add(buildCombination);
            settings.combinations.Add(uploadCombination);
            settings.platforms.Add(build);
            settings.platforms.Add(upload);
            settings.deletions.Add(deletion);
            settings.showRunResults = runResults;
            if (runResults)
            {
                settings.runPlatformKeys.Add(DemoPipeline.RunPlatformKey(build));
                settings.runPlatformKeys.Add(DemoPipeline.RunPlatformKey(upload));
                settings.runDeletionKeys.Add(AvatarPresetSettings.DeletionKey("deleted", "bp-delete"));
                settings.runRowKeys.Add(PublishMatrixProjection.UploadRowKey("build", "bp-build"));
                settings.runRowKeys.Add(PublishMatrixProjection.UploadRowKey("upload", "bp-upload"));
                settings.runRowKeys.Add(PublishMatrixProjection.DeletionRowKey("deleted", "bp-delete"));
            }
            return settings;
        }

        static string LongRawLog()
        {
            return string.Join("\n", Enumerable.Range(0, 120).Select(index => "Build diagnostic line " + index +
                ": the simulated target validation recorded a detailed message that remains available for copying."));
        }

        static IEnumerator Render(AvatarPresetUploaderWindow window)
        {
            window.Repaint();
            yield return null;
            yield return null;
        }

        static IEnumerator Click(EditorWindow window, Rect rect)
        {
            Assert.That(rect.width, Is.GreaterThan(0f), "The requested control must have a real GUI rectangle.");
            Vector2 point = rect.center;
            window.SendEvent(new Event { type = EventType.MouseDown, mousePosition = point, button = 0 });
            yield return null;
            window.SendEvent(new Event { type = EventType.MouseUp, mousePosition = point, button = 0 });
            yield return null;
        }

        static IEnumerator Drag(EditorWindow window, Rect rect, float deltaY)
        {
            Assert.That(rect.width, Is.GreaterThan(0f), "The splitter must have a real GUI rectangle.");
            Vector2 start = rect.center;
            window.SendEvent(new Event { type = EventType.MouseDown, mousePosition = start, button = 0 });
            yield return null;
            Vector2 end = start + Vector2.up * deltaY;
            window.SendEvent(new Event { type = EventType.MouseDrag, mousePosition = end, button = 0 });
            yield return null;
            window.SendEvent(new Event { type = EventType.MouseUp, mousePosition = end, button = 0 });
            yield return null;
        }
    }
}
