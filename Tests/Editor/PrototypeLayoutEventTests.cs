using System;
using System.Collections;
using System.Collections.Generic;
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
        internal int tab;
        internal bool hasPending;
        internal bool hasDetail;
        internal bool filtersExpanded = true;
        internal bool pendingExpanded = true;
        internal bool includePending;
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
                    float filterWidth = filtersExpanded ? Mathf.Clamp(position.width * .29f, 165f, 260f) : 32f;
                    PrototypeLayout.DrawCombinationBody(
                        () => DrawFilters(filterWidth),
                        DrawCards);
                    combinationEventCallbacks.Add(Event.current.type + ":pending=" + (pendingGridDraws - pendingAtEventStart) +
                        ",pendingVisible=" + (pendingGridVisibleDraws - pendingVisibleAtEventStart) +
                        ",regular=" + (regularGridDraws - regularAtEventStart));
                }
                else
                {
                    PrototypeLayout.DrawPublishFrame(54f,
                        () =>
                        {
                            publishHeaderDraws++;
                            GUILayout.Label("Build & Publish", EditorStyles.boldLabel);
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
                filterScroll = EditorGUILayout.BeginScrollView(filterScroll, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
                EditorGUILayout.BeginHorizontal();
                GUILayout.Toolbar(0, new[] { "Search", "Options" });
                GUILayout.Button("Reset", GUILayout.Width(58f));
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.TextField("Name", "");
                EditorGUILayout.EndScrollView();
            }
            EditorGUILayout.EndVertical();
        }

        void DrawCards()
        {
            EditorGUILayout.BeginVertical(GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            GUILayout.Label("matching / bulk actions");
            if (hasPending && pendingExpanded) GUILayout.Label("Pending Review / actions");
            includePending = EditorGUILayout.ToggleLeft("Include pending", includePending);
            combinationsScroll = PrototypeLayout.DrawCombinationViewport(combinationsScroll, hasPending && pendingExpanded ? 620f : 310f, (viewport, scrollPosition) =>
            {
                if (Event.current.type == EventType.Repaint)
                    combinationsViewport = viewport;
                pendingGridDraws++;
                pendingGridVisibleDraws += hasPending && pendingExpanded ? 1 : 0;
                regularGridDraws++;
                GUI.Box(new Rect(0f, 0f, 150f, 140f), "Shared card viewport");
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
        [TestCase(652f, 2)]
        [TestCase(923f, 3)]
        public void ResponsiveCombinationColumnsFitCardWidth(float paneWidth, int expectedColumns)
        {
            float filterWidth = Mathf.Clamp(paneWidth * .29f, 165f, 260f);
            float gridWidth = paneWidth - filterWidth - 24f;
            Assert.That(PrototypeLayout.GridColumnCount(gridWidth, 156f, 6f), Is.EqualTo(expectedColumns));
        }

        [Test]
        public void SharedViewportVisibleRowsPrioritizeOnlyIntersectingCards()
        {
            Assert.That(PrototypeLayout.VisibleGridRows(0f, 292f, 40, 146f), Is.EqualTo(new Vector2Int(0, 2)));
            Assert.That(PrototypeLayout.VisibleGridRows(438f, 292f, 40, 146f), Is.EqualTo(new Vector2Int(3, 5)));
            Assert.That(PrototypeLayout.VisibleGridRows(0f, 292f, 0, 146f), Is.EqualTo(new Vector2Int(0, 0)));
        }

        [TestCase(2, false, 302f)]
        [TestCase(1, false, 156f)]
        [TestCase(0, false, 0f)]
        [TestCase(0, true, 38f)]
        public void SharedViewportAllocatesPendingRowsOnlyWhenVisible(int pendingRows, bool showPendingEmpty, float expectedRegularTop)
        {
            Assert.That(PrototypeLayout.CombinationRegularTop(pendingRows, showPendingEmpty, 146f, 28f, 10f),
                Is.EqualTo(expectedRegularTop));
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
