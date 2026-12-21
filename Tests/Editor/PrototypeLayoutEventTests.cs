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
                GUI.Box(contentRect, GUIContent.none);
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

                window.tab = 2;
                window.position = new Rect(80f, 80f, 620f, 440f);
                window.SendEvent(new Event { type = EventType.MouseMove, mousePosition = new Vector2(300f, 300f) });
                window.Repaint();
                yield return null;
                yield return null;

                Assert.That(window.observedEvents, Does.Contain(EventType.MouseMove));
                AssertContentBelowToolbar(window);
                Assert.That(window.contentRect.width, Is.EqualTo(window.position.width).Within(1f));
                Assert.That(window.contentRect.yMax, Is.LessThanOrEqualTo(window.position.height + 1f));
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
