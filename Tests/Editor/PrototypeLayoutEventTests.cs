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
        internal int tab;
        internal bool hasPending;
        internal bool filtersExpanded = true;
        internal bool pendingExpanded = true;
        internal bool includePending;
        internal int pendingGridDraws;
        internal int pendingGridVisibleDraws;
        internal int regularGridDraws;
        internal int publishHeaderDraws;
        internal int publishTableDraws;
        internal int publishFooterDraws;
        internal float publishTableHeight;
        internal readonly List<string> layoutTrace = new List<string>();
        internal readonly List<string> combinationEventCallbacks = new List<string>();
        internal readonly HashSet<string> repaintedStates = new HashSet<string>();
        bool hasQueuedState;
        int queuedTab;
        bool queuedHasPending;
        bool queuedFiltersExpanded;
        bool queuedPendingExpanded;
        Vector2 filterScroll;
        Vector2 pendingScroll;
        Vector2 regularScroll;

        void OnGUI()
        {
            if (Event.current.type == EventType.Layout && hasQueuedState)
            {
                tab = queuedTab;
                hasPending = queuedHasPending;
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
                contentRect = PrototypeLayout.ReserveContentRect();
                if (tab == 1)
                {
                    var layout = PrototypeLayout.Combinations(contentRect.width, contentRect.height,
                        filtersExpanded, false, pendingExpanded, hasPending ? 2 : 0);
                    PrototypeLayout.DrawCombinationBody(new Rect(contentRect.x, contentRect.y, contentRect.width, layout.bodyHeight),
                        () => DrawFilters(layout.bodyHeight),
                        () => DrawCards(layout.bodyHeight, contentRect.width - layout.filterWidth));
                    combinationEventCallbacks.Add(Event.current.type + ":pending=" + (pendingGridDraws - pendingAtEventStart) +
                        ",pendingVisible=" + (pendingGridVisibleDraws - pendingVisibleAtEventStart) +
                        ",regular=" + (regularGridDraws - regularAtEventStart));
                }
                else
                {
                    PrototypeLayout.DrawPublishFrame(contentRect, 76f, 54f,
                        () =>
                        {
                            publishHeaderDraws++;
                            GUILayout.Label("Build & Publish", EditorStyles.boldLabel);
                        },
                        tableHeight =>
                        {
                            publishTableDraws++;
                            publishTableHeight = tableHeight;
                            GUILayout.Label("Table viewport", GUILayout.Height(tableHeight));
                        },
                        () =>
                        {
                            publishFooterDraws++;
                            GUILayout.BeginHorizontal();
                            GUILayout.Button("Run demo");
                            GUILayout.EndHorizontal();
                        });
                }
            }
            if (Event.current.type == EventType.Repaint)
                repaintedStates.Add(StateKey(tab, hasPending, filtersExpanded, pendingExpanded));
        }

        internal static string StateKey(int tab, bool hasPending, bool filtersExpanded, bool pendingExpanded)
        {
            return tab + ":" + hasPending + ":" + filtersExpanded + ":" + pendingExpanded;
        }

        internal void QueueState(int nextTab, bool nextHasPending, bool nextFiltersExpanded, bool nextPendingExpanded)
        {
            queuedTab = nextTab;
            queuedHasPending = nextHasPending;
            queuedFiltersExpanded = nextFiltersExpanded;
            queuedPendingExpanded = nextPendingExpanded;
            hasQueuedState = true;
        }

        void DrawFilters(float height)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox, GUILayout.Width(190f), GUILayout.Height(height));
            filtersExpanded = EditorGUILayout.Foldout(filtersExpanded, "Filters", true);
            if (filtersExpanded)
            {
                filterScroll = EditorGUILayout.BeginScrollView(filterScroll, GUILayout.ExpandHeight(true));
                EditorGUILayout.BeginHorizontal();
                GUILayout.Toolbar(0, new[] { "Search", "Options" });
                GUILayout.Button("Reset", GUILayout.Width(58f));
                EditorGUILayout.EndHorizontal();
                EditorGUILayout.TextField("Name", "");
                EditorGUILayout.EndScrollView();
            }
            EditorGUILayout.EndVertical();
        }

        void DrawCards(float height, float width)
        {
            PrototypeLayout.DrawCombinationCards(height, hasPending ? 4 : 2, hasPending ? 2 : 0,
                ref pendingExpanded, ref includePending,
                () => GUILayout.Button("Pending actions...", GUILayout.Width(130f)),
                () => GUILayout.Button("Bulk enabled...", GUILayout.Width(120f)),
                (pendingHeight, visible) =>
                {
                    pendingGridDraws++;
                    if (visible) pendingGridVisibleDraws++;
                    DrawGrid(ref pendingScroll, pendingHeight, width, visible);
                },
                regularHeight => { regularGridDraws++; DrawGrid(ref regularScroll, regularHeight, width); });
        }

        void DrawGrid(ref Vector2 scroll, float height, float width, bool visible = true)
        {
            Trace("DrawGrid visible=" + visible);
            float reservedHeight = visible ? Mathf.Max(38f, height) : 0f;
            Rect viewport;
            try
            {
                viewport = GUILayoutUtility.GetRect(width, reservedHeight, GUILayout.ExpandWidth(true), GUILayout.Height(reservedHeight));
            }
            catch (System.ArgumentException)
            {
                Debug.LogError("Prototype layout event trace before DrawGrid failure:\n" + string.Join("\n", layoutTrace));
                throw;
            }
            if (!visible) return;
            scroll = GUI.BeginScrollView(viewport, scroll, new Rect(0f, 0f, width - 16f, 300f));
            GUI.Box(new Rect(0f, 0f, 150f, 140f), "Card");
            GUI.EndScrollView();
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
        [UnityTest]
        public IEnumerator ReservedContentFollowsToolbarAcrossRepaintInputAndResize()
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
                AssertContentBelowToolbar(window);
                Assert.That(window.pendingGridDraws, Is.GreaterThan(0));
                Assert.That(window.pendingGridVisibleDraws, Is.Zero);
                Assert.That(window.regularGridDraws, Is.GreaterThan(0));
                AssertCombinationEventCallbacks(window, 0);

                window.QueueState(1, true, true, true);
                yield return WaitForState(window, 1, true, true, true);
                AssertContentBelowToolbar(window);
                Assert.That(window.pendingGridDraws, Is.GreaterThan(0));
                Assert.That(window.pendingGridVisibleDraws, Is.GreaterThan(0));
                int expandedPendingGridDraws = window.pendingGridDraws;
                int expandedVisibleGridDraws = window.pendingGridVisibleDraws;
                AssertCombinationEventCallbacks(window, 1);

                window.QueueState(1, true, false, false);
                yield return WaitForState(window, 1, true, false, false);
                AssertContentBelowToolbar(window);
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
                AssertContentBelowToolbar(window);
                Assert.That(window.contentRect.width, Is.EqualTo(window.position.width).Within(1f));
                Assert.That(window.contentRect.yMax, Is.LessThanOrEqualTo(window.position.height + 1f));
                Assert.That(window.publishHeaderDraws, Is.GreaterThan(0));
                Assert.That(window.publishTableDraws, Is.GreaterThan(0));
                Assert.That(window.publishFooterDraws, Is.GreaterThan(0));
                Assert.That(window.publishTableHeight, Is.EqualTo(window.contentRect.height - 130f).Within(1f));
            }
            finally
            {
                window.Close();
                UnityEngine.Object.DestroyImmediate(window);
            }
        }

        static void AssertContentBelowToolbar(PrototypeLayoutEventWindow window)
        {
            Assert.That(window.contentRect.y, Is.GreaterThanOrEqualTo(window.toolbarRect.yMax));
            Assert.That(window.contentRect.height, Is.GreaterThan(0f));
            Assert.That(window.contentRect.yMax, Is.LessThanOrEqualTo(window.position.height + 1f));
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

            Assert.That(HasCallback(window, EventType.Layout, 0), Is.True,
                "Expected one pending and regular grid callback with no resolved pending height during Layout.\n" + diagnostics);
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
            bool filtersExpanded, bool pendingExpanded)
        {
            for (int frame = 0; frame < 20; frame++)
            {
                if (window.tab == tab && window.hasPending == hasPending &&
                    window.filtersExpanded == filtersExpanded && window.pendingExpanded == pendingExpanded &&
                    window.repaintedStates.Contains(PrototypeLayoutEventWindow.StateKey(tab, hasPending, filtersExpanded, pendingExpanded)))
                    yield break;
                window.Repaint();
                yield return null;
            }
            Assert.That(window.tab, Is.EqualTo(tab));
            Assert.That(window.hasPending, Is.EqualTo(hasPending));
            Assert.That(window.filtersExpanded, Is.EqualTo(filtersExpanded));
            Assert.That(window.pendingExpanded, Is.EqualTo(pendingExpanded));
            Assert.That(window.repaintedStates, Does.Contain(
                PrototypeLayoutEventWindow.StateKey(tab, hasPending, filtersExpanded, pendingExpanded)));
        }
    }
}
