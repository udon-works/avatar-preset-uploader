using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace UdonWorks.AvatarPresetUploader.Tests
{
    internal sealed class PrototypeLayoutEventWindow : EditorWindow
    {
        internal readonly HashSet<EventType> observedEvents = new HashSet<EventType>();
        internal Rect toolbarRect;
        internal Rect contentRect;
        internal Rect combinationsViewport;
        internal Rect dividerRect;
        internal Rect includePendingRect;
        internal int tab;
        internal bool hasPending;
        internal bool hasDetail;
        internal bool filtersExpanded = true;
        internal bool pendingExpanded = true;
        internal bool includePending;
        internal bool includePendingInsideViewport;
        internal float preferredFilterWidthRatio = .24f;
        readonly CombinationFilterDivider divider = new CombinationFilterDivider();
        internal int pendingGridDraws;
        internal int pendingGridVisibleDraws;
        internal int regularGridDraws;
        internal int publishHeaderDraws;
        internal int publishTableDraws;
        internal int publishFooterDraws;
        internal Rect publishHeaderRect;
        internal Rect publishFooterRect;
        internal float publishTableHeight;
        internal readonly List<string> layoutTrace = new List<string>();
        internal readonly List<string> combinationEventCallbacks = new List<string>();
        internal readonly HashSet<string> repaintedStates = new HashSet<string>();
        bool hasQueuedState;
        int queuedTab;
        bool queuedHasPending;
        bool queuedHasDetail;
        bool queuedFiltersExpanded;
        bool queuedPendingExpanded;
        Vector2 filterScroll;
        Vector2 combinationsScroll;

        void OnGUI()
        {
            if (Event.current.type == EventType.Layout && hasQueuedState)
            {
                tab = queuedTab;
                hasPending = queuedHasPending;
                hasDetail = queuedHasDetail;
                filtersExpanded = queuedFiltersExpanded;
                pendingExpanded = queuedPendingExpanded;
                hasQueuedState = false;
            }
            observedEvents.Add(Event.current.type);
            int pendingAtEventStart = pendingGridDraws;
            int pendingVisibleAtEventStart = pendingGridVisibleDraws;
            int regularAtEventStart = regularGridDraws;
            Trace("OnGUI");
            GUILayout.Space(5f);
            EditorGUILayout.HelpBox("Prototype", MessageType.Info);
            tab = GUILayout.Toolbar(tab, new[] { "Configure", "Combinations", "Build & Publish" }, GUILayout.Height(26f));
            toolbarRect = GUILayoutUtility.GetLastRect();
            if (tab == 0)
            {
                contentRect = Rect.zero;
                GUILayout.Label("Configure content");
            }
            else
            {
                if (tab == 1)
                {
                    float filterWidth = PrototypeLayout.CombinationFilterPanelWidth(position.width, filtersExpanded,
                        preferredFilterWidthRatio);
                    PrototypeLayout.DrawCombinationBody(
                        () => DrawFilters(filterWidth),
                        rect =>
                        {
                            dividerRect = rect;
                            divider.Draw(rect, position.width, ref preferredFilterWidthRatio, filtersExpanded);
                        },
                        DrawCards);
                    combinationEventCallbacks.Add(Event.current.type + ":pending=" + (pendingGridDraws - pendingAtEventStart) +
                        ",pendingVisible=" + (pendingGridVisibleDraws - pendingVisibleAtEventStart) +
                        ",regular=" + (regularGridDraws - regularAtEventStart));
                }
                else
                {
                    PrototypeLayout.DrawPublishFrame(
                        () =>
                        {
                            publishHeaderDraws++;
                            GUILayout.Label("Build & Publish", EditorStyles.boldLabel);
                            if (hasPending)
                            {
                                EditorGUILayout.BeginHorizontal();
                                EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true));
                                EditorGUILayout.HelpBox("Pending combinations remain visible in a separate warning area with Review navigation.",
                                    MessageType.Warning, true);
                                EditorGUILayout.EndVertical();
                                GUILayout.Button("Review", EditorStyles.miniButton, GUILayout.Width(68f));
                                EditorGUILayout.EndHorizontal();
                            }
                            if (Event.current.type == EventType.Repaint) publishHeaderRect = GUILayoutUtility.GetLastRect();
                        },
                        () => PrototypeLayout.DrawPublishViewport(tableRect =>
                        {
                            publishTableDraws++;
                            contentRect = tableRect;
                            publishTableHeight = tableRect.height;
                            GUI.Label(tableRect, "Table viewport");
                        }),
                        () =>
                        {
                            publishFooterDraws++;
                            GUILayout.BeginHorizontal();
                            GUILayout.Button("Run demo");
                            GUILayout.EndHorizontal();
                            if (Event.current.type == EventType.Repaint) publishFooterRect = GUILayoutUtility.GetLastRect();
                        });
                }
            }
            if (Event.current.type == EventType.Repaint)
                repaintedStates.Add(StateKey(tab, hasPending, hasDetail, filtersExpanded, pendingExpanded));
        }

        internal static string StateKey(int tab, bool hasPending, bool hasDetail, bool filtersExpanded, bool pendingExpanded)
        {
            return tab + ":" + hasPending + ":" + hasDetail + ":" + filtersExpanded + ":" + pendingExpanded;
        }

        internal void QueueState(int nextTab, bool nextHasPending, bool nextFiltersExpanded, bool nextPendingExpanded, bool nextHasDetail = false)
        {
            queuedTab = nextTab;
            queuedHasPending = nextHasPending;
            queuedHasDetail = nextHasDetail;
            queuedFiltersExpanded = nextFiltersExpanded;
            queuedPendingExpanded = nextPendingExpanded;
            hasQueuedState = true;
        }

        void DrawFilters(float filterWidth)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox, GUILayout.Width(filterWidth), GUILayout.ExpandHeight(true));
            bool filtersWereExpanded = filtersExpanded;
            filtersExpanded = EditorGUILayout.Foldout(filtersWereExpanded, "Filters", true);
            if (filtersWereExpanded)
            {
                filterScroll.x = 0f;
                filterScroll = EditorGUILayout.BeginScrollView(filterScroll, false, false,
                    GUILayout.Width(Mathf.Max(1f, filterWidth - 34f)), GUILayout.ExpandHeight(true));
                EditorGUILayout.BeginHorizontal();
                GUILayout.Toolbar(0, new[] { "Name", "Options" }, GUILayout.Width(Mathf.Max(1f, filterWidth - 50f)));
                EditorGUILayout.EndHorizontal();
                GUILayout.Label("Name");
                EditorGUILayout.TextField("", GUILayout.Width(Mathf.Max(1f, filterWidth - 34f)));
                EditorGUILayout.EndScrollView();
            }
            EditorGUILayout.EndVertical();
        }

        void DrawCards()
        {
            EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            GUILayout.Label("matching / bulk actions");
            float pendingHeaderHeight = hasPending ? 26f : 0f;
            float pendingGridHeight = hasPending && pendingExpanded ? 310f : 0f;
            float regularTop = hasPending ? pendingHeaderHeight + pendingGridHeight + 10f : 0f;
            float regularCardsTop = regularTop + 26f + 4f;
            combinationsScroll = PrototypeLayout.DrawCombinationViewport(combinationsScroll,
                regularCardsTop + 310f, (viewport, scrollPosition) =>
            {
                if (Event.current.type == EventType.Repaint)
                    combinationsViewport = viewport;
                if (hasPending) GUI.Label(new Rect(6f, 0f, viewport.width - 22f, pendingHeaderHeight), "Pending Review / actions");
                pendingGridDraws++;
                pendingGridVisibleDraws += hasPending && pendingExpanded ? 1 : 0;
                regularGridDraws++;
                if (pendingGridHeight > 0f) GUI.Box(new Rect(0f, pendingHeaderHeight + 4f, 150f, 140f), "Pending card");
                GUI.Label(new Rect(6f, regularTop, viewport.width - 22f, 26f), "All Combinations (1)");
                includePendingRect = new Rect(Mathf.Max(6f, viewport.width - 190f), regularTop, 180f, 26f);
                includePending = GUI.Toggle(includePendingRect, includePending, "Include pending");
                includePendingInsideViewport = true;
                GUI.Box(new Rect(0f, regularCardsTop, 150f, 140f), "Regular card");
            });
            EditorGUILayout.EndVertical();
        }

        void Trace(string point)
        {
            layoutTrace.Add(Event.current.type + " " + point + " tab=" + tab + " pending=" + hasPending +
                " pendingExpanded=" + pendingExpanded + " filtersExpanded=" + filtersExpanded +
                " includePending=" + includePending + " pendingGrid=" + pendingGridDraws +
                " regularGrid=" + regularGridDraws +
                " layoutGroup=" + CurrentLayoutGroup());
        }

        static string CurrentLayoutGroup()
        {
            try
            {
                const BindingFlags flags = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
                var utility = typeof(GUILayoutUtility);
                object cache = utility.GetProperty("current", flags)?.GetValue(null, null) ?? utility.GetField("current", flags)?.GetValue(null);
                if (cache == null) return "unavailable";
                var cacheType = cache.GetType();
                object group = cacheType.GetField("topLevel", flags)?.GetValue(cache);
                if (group == null) return "unavailable";
                var groupType = group.GetType();
                var entries = groupType.GetField("entries", flags)?.GetValue(group) as ICollection;
                object cursor = groupType.GetField("m_Cursor", flags)?.GetValue(group);
                return (cursor ?? "?") + "/" + (entries?.Count.ToString() ?? "?");
            }
            catch
            {
                return "unavailable";
            }
        }
    }

    public sealed class PrototypeLayoutEventTests
    {
        [TestCase(583f, 931f, 2)]
        [TestCase(620f, 440f, 2)]
        [TestCase(652f, 923f, 3)]
        [TestCase(923f, 923f, 4)]
        [TestCase(1200f, 800f, 5)]
        public void ResponsiveCombinationColumnsUseRepresentativeAvailableWidthsWithinCompactBounds(float windowWidth, float windowHeight, int expectedColumns)
        {
            float filterWidth = PrototypeLayout.CombinationFilterPanelWidth(windowWidth, true);
            float viewportWidth = windowWidth - filterWidth - PrototypeLayout.CombinationFilterDividerWidth - 30f;
            const float scrollbarGutter = 19f;
            float contentWidth = PrototypeLayout.CombinationViewportContentWidth(viewportWidth, scrollbarGutter);
            int columns = PrototypeLayout.GridColumnCount(contentWidth, 140f, 200f, 6f);
            float cardWidth = PrototypeLayout.GridCardWidth(contentWidth, columns, 6f);
            Vector2Int visibleRows = PrototypeLayout.VisibleGridRows(-32f, windowHeight - 280f, 20, 174f);
            Assert.That(columns, Is.EqualTo(expectedColumns));
            Assert.That(cardWidth, Is.InRange(140f, 200f));
            Assert.That(columns * cardWidth + (columns - 1) * 6f, Is.EqualTo(contentWidth).Within(.01f));
            Assert.That(visibleRows.x, Is.Zero);
            Assert.That(visibleRows.y, Is.GreaterThan(0));
        }

        [Test]
        public void PreferredFilterWidthDefaultsToTwentyFourPercentAndClampDoesNotRewritePreference()
        {
            Assert.That(PrototypeLayout.CombinationFilterPanelWidth(1200f, true), Is.EqualTo(288f).Within(.01f));
            Assert.That(PrototypeLayout.CombinationFilterPanelWidth(583f, true), Is.EqualTo(160f).Within(.01f));
            Assert.That(PrototypeLayout.CombinationFilterPanelWidth(620f, true), Is.EqualTo(160f).Within(.01f));
            Assert.That(PrototypeLayout.CombinationFilterPanelWidth(652f, true), Is.EqualTo(160f).Within(.01f));
            Assert.That(PrototypeLayout.CombinationFilterPanelWidth(620f, false), Is.EqualTo(32f));

            float savedRatio = .72f;
            float narrowWidth = PrototypeLayout.CombinationFilterPanelWidth(583f, true, savedRatio);
            Assert.That(narrowWidth, Is.EqualTo(377f).Within(.01f));
            Assert.That(savedRatio, Is.EqualTo(.72f), "A resize clamp must not replace the preferred ratio.");
        }

        [Test]
        public void MatchingSummaryCountsFilteredDecisionsOnceAndRegularHeadingUsesItsVisibleCount()
        {
            var settings = ScriptableObject.CreateInstance<AvatarPresetSettings>();
            try
            {
                settings.combinations.AddRange(new[]
                {
                    new CombinationRecord { id = "pending", wasPresent = true, decision = CombinationDecision.Pending },
                    new CombinationRecord { id = "enabled", wasPresent = true, decision = CombinationDecision.Enabled },
                    new CombinationRecord { id = "disabled", wasPresent = true, decision = CombinationDecision.Disabled }
                });
                List<CombinationRecord> filtered = CombinationFilterEngine.Filter(settings);
                List<CombinationRecord> pending = CombinationFilterEngine.PendingReview(filtered);
                List<CombinationRecord> regular = CombinationFilterEngine.Regular(filtered, true);
                Assert.That(AvatarPresetUploaderWindow.CombinationResultSummary(filtered),
                    Is.EqualTo("3 matching | 1 pending | 1 enabled | 1 disabled"));
                Assert.That(AvatarPresetUploaderWindow.RegularHeaderLabel(regular.Count),
                    Is.EqualTo("All Combinations (3)"));
                Assert.That(pending.Count + regular.Count, Is.EqualTo(4),
                    "A Pending card may appear in both sections without increasing matching decision counts.");
                Assert.That(CombinationFilterEngine.Regular(filtered, false).Count, Is.EqualTo(2));
            }
            finally { UnityEngine.Object.DestroyImmediate(settings); }
        }

        [Test]
        public void NameResetControlAppearsForOverridesOrWhileEditingAndNeverEnablesWithoutOverride()
        {
            Assert.That(AvatarPresetUploaderWindow.CardNameResetVisible(false, false), Is.False);
            Assert.That(AvatarPresetUploaderWindow.CardNameResetVisible(false, true), Is.True);
            Assert.That(AvatarPresetUploaderWindow.CardNameResetVisible(true, false), Is.True);
            Assert.That(AvatarPresetUploaderWindow.CardNameResetVisible(true, true), Is.True);
        }

        [Test]
        public void OpenConfigureActionReturnsFromCombinationsToConfigure()
        {
            var window = ScriptableObject.CreateInstance<AvatarPresetUploaderWindow>();
            try
            {
                var tab = typeof(AvatarPresetUploaderWindow).GetField("tab",
                    BindingFlags.Instance | BindingFlags.NonPublic);
                tab.SetValue(window, 1);
                window.OpenConfigure();
                Assert.That(tab.GetValue(window), Is.EqualTo(0));
            }
            finally { UnityEngine.Object.DestroyImmediate(window); }
        }

        [Test]
        public void FilterDividerDragClampsAndResizePreservesPreferenceAndPreferenceReloads()
        {
            float preferredWidthRatio = .24f;
            Assert.That(CombinationFilterDivider.ApplyDragDelta(620f, 288f, -1000f,
                ref preferredWidthRatio), Is.True);
            Assert.That(preferredWidthRatio, Is.EqualTo(160f / 620f).Within(.01f),
                "Dragging left clamps to the minimum filter pane width.");

            Assert.That(CombinationFilterDivider.ApplyDragDelta(620f, 160f, 1000f,
                ref preferredWidthRatio), Is.True);
            float savedRatio = 414f / 620f;
            Assert.That(preferredWidthRatio, Is.EqualTo(savedRatio).Within(.01f),
                "Dragging right clamps to the minimum card viewport width.");
            Assert.That(PrototypeLayout.CombinationFilterPanelWidth(583f, true, savedRatio),
                Is.EqualTo(377f).Within(.01f));
            Assert.That(preferredWidthRatio, Is.EqualTo(savedRatio),
                "Changing window size must preserve the persisted preferred ratio.");

            var settings = ScriptableObject.CreateInstance<AvatarPresetSettings>();
            var restored = ScriptableObject.CreateInstance<AvatarPresetSettings>();
            try
            {
                settings.filterPanePreferredWidthRatio = savedRatio;
                EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(settings), restored);
                Assert.That(restored.filterPanePreferredWidthRatio, Is.EqualTo(savedRatio));
            }
            finally
            {
                UnityEngine.Object.DestroyImmediate(settings);
                UnityEngine.Object.DestroyImmediate(restored);
            }
        }

        [TestCase(583f)]
        [TestCase(620f)]
        [TestCase(652f)]
        [TestCase(923f)]
        public void NarrowFilterContentFitsInsidePanelAndScrollbarReservation(float windowWidth)
        {
            float panelWidth = PrototypeLayout.CombinationFilterPanelWidth(windowWidth, true);
            const float padding = 16f;
            const float scrollbarGutter = 19f;
            float contentWidth = PrototypeLayout.CombinationFilterContentWidth(panelWidth, padding, scrollbarGutter);
            Assert.That(contentWidth + scrollbarGutter, Is.LessThanOrEqualTo(panelWidth - padding - 2f));
            Assert.That(contentWidth - padding, Is.GreaterThan(0f), "Nested group controls keep a positive inner width.");
        }

        [Test]
        public void ScrollbarReservationUsesThemeStyleWhenItExceedsMinimum()
        {
            var scrollbar = new GUIStyle { fixedWidth = 19f, margin = new RectOffset(1, 2, 0, 0) };
            Assert.That(PrototypeLayout.ScrollbarGutter(scrollbar, 16f), Is.EqualTo(22f));
            Assert.That(PrototypeLayout.ScrollbarGutter(null, 16f), Is.EqualTo(16f));
        }

        [TestCase(620f)]
        [TestCase(750f)]
        [TestCase(1200f)]
        public void PublishColumnsStayInsideTheMatrixAtNarrowAndNormalWidths(float windowWidth)
        {
            float contentWidth = PrototypeLayout.CombinationViewportContentWidth(windowWidth - 20f, 16f);
            float nameWidth = PrototypeLayout.PublishNameColumnWidth(contentWidth);
            float platformWidth = PrototypeLayout.PublishPlatformColumnWidth(contentWidth, nameWidth);
            float platformStart = nameWidth + 58f;

            Assert.That(nameWidth, Is.GreaterThan(0f));
            Assert.That(platformWidth, Is.GreaterThanOrEqualTo(32f));
            Assert.That(platformStart + platformWidth * 3f + 3f, Is.LessThanOrEqualTo(contentWidth + .01f),
                "Avatar, identity, and all platform columns must not overlap or clip at the supported widths.");
            float popupWidth = PublishIdsPopup.WidthForAvailable(windowWidth);
            float popupX = PrototypeLayout.ClampPublishPopupX(windowWidth - 24f, 0f, windowWidth, popupWidth);
            Assert.That(popupX, Is.GreaterThanOrEqualTo(8f));
            Assert.That(popupX + popupWidth, Is.LessThanOrEqualTo(windowWidth - 8f),
                "The full ID popup stays inside the Build & Publish editor window near its right edge.");
        }

        [Test]
        public void HeaderWrapsAtNarrowPaneAndAdvancedMatchingExistsOnlyForOptionsMode()
        {
            Assert.That(PrototypeLayout.WrapCombinationHeader(340f, 240f, 104f), Is.True);
            Assert.That(PrototypeLayout.WrapCombinationHeader(420f, 240f, 104f), Is.False);
            Assert.That(PrototypeLayout.ShowAdvancedCombinationMatching(CombinationFilterMode.SearchByName, true), Is.False);
            Assert.That(PrototypeLayout.ShowAdvancedCombinationMatching(CombinationFilterMode.FilterByOptions, true), Is.True);
            Assert.That(PrototypeLayout.ShowAdvancedCombinationMatching(CombinationFilterMode.FilterByOptions, false), Is.False);
        }

        [Test]
        public void LongFilterLabelsTruncateToControlWidthAndKeepFullTooltipSource()
        {
            const string fullLabel = "A very long group name · Multiple Allowed (12 conditions)";
            string shortLabel = PrototypeLayout.FitFilterLabel(fullLabel, 72f,
                content => content.text.Length * 7f);
            Assert.That(shortLabel.Length, Is.LessThan(fullLabel.Length));
            Assert.That(shortLabel, Does.EndWith("..."));
            Assert.That(PrototypeLayout.FitFilterLabel(fullLabel, 1000f,
                content => content.text.Length * 7f), Is.EqualTo(fullLabel));
        }

        [Test]
        public void ThumbnailFillsCardInnerWidthAtCachedTextureAspectRatio()
        {
            float textureAspectRatio = (float)CombinationThumbnailCache.ThumbnailWidth /
                CombinationThumbnailCache.ThumbnailHeight;
            foreach (float cardWidth in new[] { 140f, 173.5f, 200f })
            {
                float innerWidth = cardWidth - 10f;
                float thumbnailHeight = PrototypeLayout.CombinationThumbnailHeight(innerWidth, textureAspectRatio);
                Assert.That(innerWidth / thumbnailHeight, Is.EqualTo(textureAspectRatio).Within(.001f));
                Assert.That(thumbnailHeight + 53f, Is.LessThan(144f));
            }
        }

        [TestCase(20f, 20f, 10f, 50f, 170f)]
        [TestCase(40f, 100f, 20f, 18f, 178f)]
        [TestCase(40f, 200f, 20f, 40f, 300f)]
        [TestCase(40f, 800f, 20f, 40f, 440f)]
        public void DetailsPopupHeightTracksMeasuredWrappedContentWithinScrollBounds(
            float headingHeight, float wrappedContentHeight, float controlHeight, float verticalChrome, float expectedHeight)
        {
            Assert.That(PrototypeLayout.CombinationInfoPopupHeight(headingHeight, wrappedContentHeight,
                controlHeight, verticalChrome, 170f, 440f),
                Is.EqualTo(expectedHeight));
        }

        [Test]
        public void PendingAndConfirmedDecisionCuesAndTooltipsStayDistinct()
        {
            Assert.That(AvatarPresetUploaderWindow.DecisionStatusText(CombinationDecision.Pending), Is.EqualTo("Pending"));
            Assert.That(AvatarPresetUploaderWindow.DecisionButtonText(CombinationDecision.Pending, true, true), Is.EqualTo("☆ ✓"));
            Assert.That(AvatarPresetUploaderWindow.DecisionButtonText(CombinationDecision.Pending, true, false), Is.EqualTo("✕"));
            Assert.That(AvatarPresetUploaderWindow.DecisionButtonText(CombinationDecision.Pending, false, true), Is.EqualTo("✓"));
            Assert.That(AvatarPresetUploaderWindow.DecisionButtonText(CombinationDecision.Pending, false, false), Is.EqualTo("☆ ✕"));
            Assert.That(AvatarPresetUploaderWindow.DecisionButtonText(CombinationDecision.Enabled, true, true), Is.EqualTo("✓"));
            Assert.That(AvatarPresetUploaderWindow.DecisionButtonText(CombinationDecision.Enabled, true, false), Is.EqualTo("✕"));
            Assert.That(AvatarPresetUploaderWindow.DecisionButtonText(CombinationDecision.Disabled, false, true), Is.EqualTo("✓"));
            Assert.That(AvatarPresetUploaderWindow.DecisionButtonText(CombinationDecision.Disabled, false, false), Is.EqualTo("✕"));
            Assert.That(AvatarPresetUploaderWindow.DecisionButtonText(CombinationDecision.Pending, true, true),
                Does.Not.Contain("Enable").And.Not.Contain("Disable"));
            const float minimumCardWidth = 140f;
            const float cardHorizontalPadding = 10f;
            const float buttonGap = 6f;
            float minimumButtonWidth = (minimumCardWidth - cardHorizontalPadding - buttonGap) / 2f;
            foreach (string iconLabel in new[] { "☆ ✓", "☆ ✕", "✓", "✕" })
                Assert.That(EditorStyles.miniButton.CalcSize(new GUIContent(iconLabel)).x,
                    Is.LessThanOrEqualTo(minimumButtonWidth), "Icon label must fit the existing minimum-width card button.");
            Assert.That(AvatarPresetUploaderWindow.DecisionButtonTooltip(CombinationDecision.Pending, true, true, "Enable"),
                Is.EqualTo("Recommended: Enable. Click to confirm the recommendation."));
            Assert.That(AvatarPresetUploaderWindow.DecisionButtonTooltip(CombinationDecision.Pending, true, false, "Disable"),
                Is.EqualTo("Not recommended: Disable. Click to override the recommendation and confirm."));
            Assert.That(AvatarPresetUploaderWindow.DecisionButtonTooltip(CombinationDecision.Pending, false, true, "Enable"),
                Is.EqualTo("Not recommended: Enable. Click to override the recommendation and confirm."));
            Assert.That(AvatarPresetUploaderWindow.DecisionButtonTooltip(CombinationDecision.Pending, false, false, "Disable"),
                Is.EqualTo("Recommended: Disable. Click to confirm the recommendation."));
            Assert.That(AvatarPresetUploaderWindow.DecisionButtonTooltip(CombinationDecision.Enabled, false, true, "Enable"),
                Is.EqualTo("Set the actual decision to Enable."));
            Assert.That(AvatarPresetUploaderWindow.DecisionButtonTooltip(CombinationDecision.Enabled, false, false, "Disable"),
                Is.EqualTo("Set the actual decision to Disable."));
            Assert.That(AvatarPresetUploaderWindow.DecisionButtonTooltip(CombinationDecision.Disabled, true, true, "Enable"),
                Is.EqualTo("Set the actual decision to Enable."));
            Assert.That(AvatarPresetUploaderWindow.DecisionButtonTooltip(CombinationDecision.Disabled, true, false, "Disable"),
                Is.EqualTo("Set the actual decision to Disable."));
        }

        [Test]
        public void PendingReviewPanelAllocatesOnlyItsVisibleContentAndSeparatesRegularList()
        {
            Assert.That(PrototypeLayout.PendingReviewPanelHeight(false, true, true, 174f, false, 26f, 28f), Is.Zero);
            Assert.That(PrototypeLayout.PendingReviewRegularTop(false, 0f), Is.Zero,
                "No pending combinations leave no panel or regular-list gap.");

            float collapsedHeight = PrototypeLayout.PendingReviewPanelHeight(true, false, false, 0f, false, 26f, 28f);
            Assert.That(collapsedHeight, Is.EqualTo(38f), "A collapsed section encloses its header and padding only.");
            Assert.That(PrototypeLayout.PendingReviewRegularTop(true, collapsedHeight), Is.EqualTo(54f));

            float expandedCardsHeight = PrototypeLayout.PendingReviewPanelHeight(true, true, true, 174f, false, 26f, 28f);
            Assert.That(expandedCardsHeight, Is.EqualTo(216f));
            Assert.That(PrototypeLayout.PendingReviewRegularTop(true, expandedCardsHeight), Is.EqualTo(232f));

            float filteredEmptyHeight = PrototypeLayout.PendingReviewPanelHeight(true, true, false, 0f, true, 26f, 28f);
            Assert.That(filteredEmptyHeight, Is.EqualTo(70f), "The filtered-empty message remains inside the attention panel.");
            Assert.That(PrototypeLayout.PendingReviewRegularTop(true, filteredEmptyHeight), Is.EqualTo(86f));
        }

        [TestCase(583f, 2)]
        [TestCase(620f, 2)]
        [TestCase(652f, 2)]
        [TestCase(1200f, 5)]
        public void PendingGridUsesInsetWidthForColumnsAndCardSizing(float windowWidth, int expectedColumns)
        {
            float filterWidth = PrototypeLayout.CombinationFilterPanelWidth(windowWidth, true, .24f);
            float viewportWidth = windowWidth - filterWidth - PrototypeLayout.CombinationFilterDividerWidth - 30f;
            float contentWidth = PrototypeLayout.CombinationViewportContentWidth(viewportWidth, 16f);
            float pendingWidth = PrototypeLayout.PendingReviewInnerWidth(contentWidth);
            int columns = PrototypeLayout.GridColumnCount(pendingWidth, 140f, 200f, 6f);
            float cardWidth = PrototypeLayout.GridCardWidth(pendingWidth, columns, 6f);

            Assert.That(PrototypeLayout.PendingReviewContentOffset, Is.EqualTo(12f));
            Assert.That(pendingWidth, Is.EqualTo(contentWidth - 24f));
            Assert.That(columns, Is.EqualTo(expectedColumns));
            Assert.That(cardWidth, Is.AtLeast(140f));
            if (cardWidth > 200f)
                Assert.That(PrototypeLayout.GridCardWidth(pendingWidth, columns + 1, 6f), Is.LessThan(140f),
                    "Adding a column would violate the minimum card width.");
            else
                Assert.That(cardWidth, Is.AtMost(200f));
        }

        [Test]
        public void SharedViewportVisibleRowsPrioritizeOnlyIntersectingCards()
        {
            Assert.That(PrototypeLayout.VisibleGridRows(0f, 348f, 40, 174f), Is.EqualTo(new Vector2Int(0, 2)));
            Assert.That(PrototypeLayout.VisibleGridRows(522f, 348f, 40, 174f), Is.EqualTo(new Vector2Int(3, 5)));
            Assert.That(PrototypeLayout.VisibleGridRows(-200f, 100f, 40, 174f), Is.EqualTo(new Vector2Int(0, 0)));
            Assert.That(PrototypeLayout.VisibleGridRows(0f, 292f, 0, 174f), Is.EqualTo(new Vector2Int(0, 0)));
        }

        [Test]
        public void VariableGridRowsUseTallestCardAndKeepVisibilityOffsetsConsistent()
        {
            float[] rowHeights = PrototypeLayout.GridRowHeights(new[] { 40f, 70f, 35f, 55f, 120f }, 2, 6f);
            Assert.That(rowHeights, Is.EqualTo(new[] { 76f, 61f, 126f }));
            Assert.That(PrototypeLayout.GridRowTop(rowHeights, 2), Is.EqualTo(137f));
            Assert.That(PrototypeLayout.GridRowsHeight(rowHeights), Is.EqualTo(263f));
            Assert.That(PrototypeLayout.VisibleGridRows(0f, 76f, rowHeights), Is.EqualTo(new Vector2Int(0, 1)));
            Assert.That(PrototypeLayout.VisibleGridRows(76f, 61f, rowHeights), Is.EqualTo(new Vector2Int(1, 2)));
            Assert.That(PrototypeLayout.VisibleGridRows(137f, 126f, rowHeights), Is.EqualTo(new Vector2Int(2, 3)));
            Assert.That(PrototypeLayout.VisibleGridRows(-300f, 100f, rowHeights), Is.EqualTo(new Vector2Int(0, 0)));
            Assert.That(PrototypeLayout.VisibleGridRows(-32f, 100f, rowHeights), Is.EqualTo(new Vector2Int(0, 1)));
            Assert.That(PrototypeLayout.VisibleGridRows(400f, 100f, rowHeights), Is.EqualTo(new Vector2Int(3, 3)));
            Assert.That(PrototypeLayout.GridRowHeights(Array.Empty<float>(), 2, 6f), Is.Empty);
        }

        [TestCase(140f, "短い名前", 18f)]
        [TestCase(140f, "日本語のとても長い表示名を幅に合わせて折り返します", 54f)]
        [TestCase(200f, "ThisIsAnUnbrokenNameThatMustWrapAtAvailableWidth", 36f)]
        public void CardNamesUseOneLineMinimumAndWrapAtNarrowAndWideWidths(
            float cardWidth, string name, float expectedMinimumHeight)
        {
            float nameWidth = cardWidth - 58f;
            float measured = PrototypeLayout.CombinationNameHeight(name, nameWidth, 18f,
                (text, width) =>
                {
                    float glyphWidth = text.Any(character => character > 127) ? 10f : 7f;
                    return Mathf.Ceil(text.Length * glyphWidth / width) * 18f;
                });
            Assert.That(measured, Is.GreaterThanOrEqualTo(expectedMinimumHeight));
            Assert.That(measured % 18f, Is.EqualTo(0f).Within(.01f));
        }

        [Test]
        public void MissingAvatarStatusIsListLevelAndPreviewFailuresRemainCardSpecific()
        {
            Assert.That(AvatarPresetUploaderWindow.CardThumbnailStatusLabel("No source avatar"), Is.EqualTo("No preview"));
            Assert.That(AvatarPresetUploaderWindow.CardThumbnailStatusLabel("Preview unavailable"), Is.EqualTo("Preview failed"));
            Assert.That(AvatarPresetUploaderWindow.CardNameTop(100f), Is.EqualTo(103f));
            Assert.That(AvatarPresetUploaderWindow.NoSourceAvatarHelpMessage,
                Is.EqualTo("Set a source avatar in Configure to generate previews."));
            Assert.That(AvatarPresetUploaderWindow.CardThumbnailStatusLabel("Preview failed"),
                Is.EqualTo("Preview failed"));
            Assert.That(AvatarPresetUploaderWindow.CardThumbnailStatusLabel("Rendered preview · DEMO"),
                Is.EqualTo("Rendered preview · DEMO"));
        }

        [TestCase(false, 0, false, 0f)]
        [TestCase(true, 0, false, 34f)]
        [TestCase(true, 0, true, 64f)]
        [TestCase(true, 1, false, 214f)]
        [TestCase(true, 3, false, 562f)]
        public void SharedViewportPlacesRegularRowsAfterOnlyVisiblePendingContent(
            bool hasPendingHeader, int pendingRows, bool showPendingEmpty, float expectedRegularTop)
        {
            Assert.That(PrototypeLayout.CombinationRegularTop(hasPendingHeader, pendingRows,
                showPendingEmpty, 26f, 174f, 28f), Is.EqualTo(expectedRegularTop));
        }

        [Test]
        public void DuplicatePendingCardAppearancesHaveDistinctStableNameControls()
        {
            string pending = AvatarPresetUploaderWindow.CombinationNameControlName("pending", "same-id");
            string regular = AvatarPresetUploaderWindow.CombinationNameControlName("regular", "same-id");
            Assert.That(AvatarPresetUploaderWindow.CombinationNameControlName("pending", "same-id"), Is.EqualTo(pending));
            Assert.That(pending, Is.Not.EqualTo(regular));
        }

        [UnityTest]
        public IEnumerator NativeGUILayoutContentFollowsToolbarAcrossRepaintInputAndResize()
        {
            var window = ScriptableObject.CreateInstance<PrototypeLayoutEventWindow>();
            try
            {
                window.wantsMouseMove = true;
                window.position = new Rect(80f, 80f, 720f, 560f);
                window.ShowUtility();
                window.Focus();
                window.position = new Rect(80f, 80f, 720f, 560f);
                yield return null;
                yield return null;

                Assert.That(window.observedEvents, Does.Contain(EventType.Layout));
                Assert.That(window.observedEvents, Does.Contain(EventType.Repaint));
                Assert.That(window.tab, Is.Zero);
                Assert.That(window.contentRect, Is.EqualTo(Rect.zero));

                window.QueueState(1, false, true, true);
                yield return WaitForState(window, 1, false, true, true);
                AssertVisibleViewportBelowToolbar(window, window.combinationsViewport, "shared combinations");
                Assert.That(window.pendingGridDraws, Is.GreaterThan(0));
                Assert.That(window.pendingGridVisibleDraws, Is.Zero);
                Assert.That(window.regularGridDraws, Is.GreaterThan(0));
                AssertCombinationEventCallbacks(window, 0);

                window.repaintedStates.Remove(PrototypeLayoutEventWindow.StateKey(1, true, true, true, true));
                window.position = new Rect(80f, 80f, 660f, 500f);
                window.QueueState(1, true, true, true, true);
                yield return WaitForState(window, 1, true, true, true, true);
                AssertVisibleViewportBelowToolbar(window, window.combinationsViewport, "shared combinations");
                Assert.That(window.pendingGridDraws, Is.GreaterThan(0));
                Assert.That(window.pendingGridVisibleDraws, Is.GreaterThan(0));
                Assert.That(window.includePendingInsideViewport, Is.True,
                    "Include pending belongs beside All Combinations inside the shared scroll viewport.");
                AssertVisibleViewportBelowToolbar(window, window.combinationsViewport, "shared pending and regular combinations");
                int expandedPendingGridDraws = window.pendingGridDraws;
                int expandedVisibleGridDraws = window.pendingGridVisibleDraws;
                AssertCombinationEventCallbacks(window, 1);

                window.QueueState(1, true, false, false, true);
                yield return WaitForState(window, 1, true, false, false, true);
                AssertVisibleViewportBelowToolbar(window, window.combinationsViewport, "shared combinations");
                Assert.That(window.pendingGridDraws, Is.GreaterThan(expandedPendingGridDraws));
                Assert.That(window.pendingGridVisibleDraws, Is.EqualTo(expandedVisibleGridDraws));
                Assert.That(window.regularGridDraws, Is.GreaterThan(0));
                AssertCombinationEventCallbacks(window, 0);

                window.QueueState(2, false, true, false);
                window.position = new Rect(80f, 80f, 620f, 440f);
                window.Focus();
                yield return WaitForState(window, 2, false, true, false);
                yield return null;
                window.SendEvent(new Event { type = EventType.MouseMove, mousePosition = new Vector2(300f, 300f) });
                window.Repaint();
                yield return null;
                yield return null;

                Assert.That(window.observedEvents, Does.Contain(EventType.MouseMove));
                AssertVisibleViewportBelowToolbar(window, window.contentRect, "publish table");
                Assert.That(window.contentRect.width, Is.LessThanOrEqualTo(window.position.width + 1f));
                Assert.That(window.contentRect.yMax, Is.LessThanOrEqualTo(window.position.height + 1f));
                Assert.That(window.publishHeaderDraws, Is.GreaterThan(0));
                Assert.That(window.publishTableDraws, Is.GreaterThan(0));
                Assert.That(window.publishFooterDraws, Is.GreaterThan(0));
                Assert.That(window.publishTableHeight, Is.GreaterThan(0f));
                Assert.That(window.publishHeaderRect.y, Is.GreaterThanOrEqualTo(window.toolbarRect.yMax));
                Assert.That(window.contentRect.y, Is.GreaterThan(window.publishHeaderRect.yMax));
                Assert.That(window.publishFooterRect.y, Is.GreaterThan(window.contentRect.yMax));
                Assert.That(window.publishFooterRect.width, Is.GreaterThan(0f));
                Assert.That(window.publishFooterRect.height, Is.GreaterThan(0f));
                Assert.That(window.publishFooterRect.yMax, Is.LessThanOrEqualTo(window.position.height + 1f));

                window.QueueState(2, true, true, false);
                window.position = new Rect(80f, 80f, 620f, 440f);
                window.Repaint();
                yield return WaitForState(window, 2, true, true, false);
                Assert.That(window.contentRect.y, Is.GreaterThan(window.publishHeaderRect.yMax),
                    "A wrapped warning expands the measured header before the matrix viewport.");
                Assert.That(window.contentRect.yMax, Is.LessThanOrEqualTo(window.publishFooterRect.y + 1f),
                    "The table stays between the measured header and footer at narrow width.");
            }
            finally
            {
                window.Close();
                UnityEngine.Object.DestroyImmediate(window);
            }
        }

        static void AssertVisibleViewportBelowToolbar(PrototypeLayoutEventWindow window, Rect viewport, string name)
        {
            Assert.That(viewport.y, Is.GreaterThanOrEqualTo(window.toolbarRect.yMax), name + " viewport must start below the toolbar");
            Assert.That(viewport.width, Is.GreaterThan(0f), name + " viewport must have positive width");
            Assert.That(viewport.height, Is.GreaterThan(0f), name + " viewport must have positive height");
            Assert.That(viewport.yMax, Is.LessThanOrEqualTo(window.position.height + 1f), name + " viewport must remain inside the window");
        }

        static void AssertCombinationEventCallbacks(PrototypeLayoutEventWindow window, int visiblePendingGridCallbacks)
        {
            string state = "tab=" + window.tab + " hasPending=" + window.hasPending +
                " pendingExpanded=" + window.pendingExpanded + " filtersExpanded=" + window.filtersExpanded +
                " includePending=" + window.includePending + " pendingGrid=" + window.pendingGridDraws +
                " pendingVisibleGrid=" + window.pendingGridVisibleDraws + " regularGrid=" + window.regularGridDraws;
            string diagnostics = "Current state: " + state + "\nCallback entries:\n" +
                string.Join("\n", window.combinationEventCallbacks) + "\nLayout trace:\n" +
                string.Join("\n", window.layoutTrace);

            Assert.That(HasCallback(window, EventType.Layout, visiblePendingGridCallbacks), Is.True,
                "Expected pending and regular grid callbacks to match the expanded state during Layout.\n" + diagnostics);
            Assert.That(HasCallback(window, EventType.Repaint, visiblePendingGridCallbacks), Is.True,
                "Expected pendingVisible=" + visiblePendingGridCallbacks + " during Repaint.\n" + diagnostics);
        }

        static bool HasCallback(PrototypeLayoutEventWindow window, EventType expectedEvent, int expectedVisible)
        {
            foreach (string callback in window.combinationEventCallbacks)
            {
                int separator = callback.IndexOf(':');
                if (separator < 0 || !Enum.TryParse(callback.Substring(0, separator), true, out EventType eventType) ||
                    eventType != expectedEvent)
                    continue;

                int pending = -1;
                int pendingVisible = -1;
                int regular = -1;
                foreach (string field in callback.Substring(separator + 1).Split(','))
                {
                    int equals = field.IndexOf('=');
                    if (equals < 0 || !int.TryParse(field.Substring(equals + 1), out int value))
                        continue;

                    string name = field.Substring(0, equals);
                    if (string.Equals(name, "pending", StringComparison.OrdinalIgnoreCase)) pending = value;
                    else if (string.Equals(name, "pendingVisible", StringComparison.OrdinalIgnoreCase)) pendingVisible = value;
                    else if (string.Equals(name, "regular", StringComparison.OrdinalIgnoreCase)) regular = value;
                }

                if (pending == 1 && regular == 1 && pendingVisible == expectedVisible)
                    return true;
            }
            return false;
        }

        static IEnumerator WaitForState(PrototypeLayoutEventWindow window, int tab, bool hasPending,
            bool filtersExpanded, bool pendingExpanded, bool hasDetail = false)
        {
            for (int frame = 0; frame < 20; frame++)
            {
                if (window.tab == tab && window.hasPending == hasPending &&
                    window.hasDetail == hasDetail && window.filtersExpanded == filtersExpanded && window.pendingExpanded == pendingExpanded &&
                    window.repaintedStates.Contains(PrototypeLayoutEventWindow.StateKey(tab, hasPending, hasDetail, filtersExpanded, pendingExpanded)))
                    yield break;
                window.Repaint();
                yield return null;
            }
            Assert.That(window.tab, Is.EqualTo(tab));
            Assert.That(window.hasPending, Is.EqualTo(hasPending));
            Assert.That(window.hasDetail, Is.EqualTo(hasDetail));
            Assert.That(window.filtersExpanded, Is.EqualTo(filtersExpanded));
            Assert.That(window.pendingExpanded, Is.EqualTo(pendingExpanded));
            Assert.That(window.repaintedStates, Does.Contain(
                PrototypeLayoutEventWindow.StateKey(tab, hasPending, hasDetail, filtersExpanded, pendingExpanded)));
        }
    }
}
