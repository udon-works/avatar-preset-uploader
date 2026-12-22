using System.Collections;
using System.Collections.Generic;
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
        internal int publishHeaderDraws;
        internal int publishTableDraws;
        internal int publishFooterDraws;
        internal float publishTableHeight;
        Vector2 filterScroll;
        Vector2 pendingScroll;
        Vector2 regularScroll;

        void OnGUI()
        {
            observedEvents.Add(Event.current.type);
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
                    GUILayout.BeginArea(contentRect);
                    PrototypeLayout.DrawCombinationBody(new Rect(0f, 0f, contentRect.width, layout.bodyHeight),
                        () => DrawFilters(layout.bodyHeight),
                        () => DrawCards(layout.bodyHeight, contentRect.width - layout.filterWidth));
                    GUILayout.EndArea();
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
                pendingHeight => DrawGrid(ref pendingScroll, pendingHeight, width),
                regularHeight => DrawGrid(ref regularScroll, regularHeight, width));
        }

        static void DrawGrid(ref Vector2 scroll, float height, float width)
        {
            var viewport = GUILayoutUtility.GetRect(width, Mathf.Max(38f, height), GUILayout.ExpandWidth(true), GUILayout.Height(Mathf.Max(38f, height)));
            scroll = GUI.BeginScrollView(viewport, scroll, new Rect(0f, 0f, width - 16f, 300f));
            GUI.Box(new Rect(0f, 0f, 150f, 140f), "Card");
            GUI.EndScrollView();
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

                window.tab = 1;
                window.Repaint();
                yield return null;
                yield return null;
                AssertContentBelowToolbar(window);

                window.hasPending = true;
                window.Repaint();
                yield return null;
                yield return null;
                AssertContentBelowToolbar(window);

                window.filtersExpanded = false;
                window.pendingExpanded = false;
                window.Repaint();
                yield return null;
                yield return null;
                AssertContentBelowToolbar(window);

                window.tab = 2;
                window.hasPending = false;
                window.position = new Rect(80f, 80f, 620f, 440f);
                window.Focus();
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
                Object.DestroyImmediate(window);
            }
        }

        static void AssertContentBelowToolbar(PrototypeLayoutEventWindow window)
        {
            Assert.That(window.contentRect.y, Is.GreaterThanOrEqualTo(window.toolbarRect.yMax));
            Assert.That(window.contentRect.height, Is.GreaterThan(0f));
            Assert.That(window.contentRect.yMax, Is.LessThanOrEqualTo(window.position.height + 1f));
        }
    }
}
