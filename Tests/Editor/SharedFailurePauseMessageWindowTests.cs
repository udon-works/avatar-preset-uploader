using System.Collections;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace UdonWorks.AvatarPresetUploader.Tests
{
    public sealed class SharedFailurePauseMessageWindowTests
    {
        const string FailureMessage = "DEMO SHARED FAILURE: simulated pipeline paused after a shared service interruption.";

        [UnityTest]
        public IEnumerator RestoredPausedRunShowsReasonAndResumeOrCancelHidesIt()
        {
            var settings = ScriptableObject.CreateInstance<AvatarPresetSettings>();
            settings.showRunResults = true;
            settings.sharedFailurePaused = true;
            settings.sharedFailureMessage = FailureMessage;
            string savedState = EditorJsonUtility.ToJson(settings);
            Object.DestroyImmediate(settings);

            settings = ScriptableObject.CreateInstance<AvatarPresetSettings>();
            EditorJsonUtility.FromJsonOverwrite(savedState, settings);
            AvatarPresetUploaderWindow window = null;
            AvatarPresetUploaderWindow.SettingsFactoryOverrideForTests = () => settings;
            try
            {
                window = ScriptableObject.CreateInstance<AvatarPresetUploaderWindow>();
                typeof(AvatarPresetUploaderWindow).GetField("tab",
                    System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic).SetValue(window, 2);
                window.position = new Rect(100f, 100f, 620f, 440f);
                window.ShowUtility();
                window.Focus();

                yield return Render(window);
                Assert.That(window.PublishSharedFailureMessageForTests, Is.EqualTo(FailureMessage),
                    "A restored paused run shows its saved shared failure reason in the results header.");

                DemoPipeline.ResumeAfterSharedFailure(settings);
                window.Repaint();
                yield return Render(window);
                Assert.That(window.PublishSharedFailureMessageForTests, Is.Empty,
                    "Resuming hides the prior pause reason immediately.");

                settings.sharedFailurePaused = true;
                window.Repaint();
                yield return Render(window);
                Assert.That(window.PublishSharedFailureMessageForTests, Is.EqualTo(FailureMessage));
                DemoPipeline.Cancel(settings);
                window.Repaint();
                yield return Render(window);
                Assert.That(window.PublishSharedFailureMessageForTests, Is.Empty,
                    "Canceling hides the prior pause reason immediately.");
            }
            finally
            {
                AvatarPresetUploaderWindow.SettingsFactoryOverrideForTests = null;
                if (window)
                {
                    window.Close();
                    Object.DestroyImmediate(window);
                }
                Object.DestroyImmediate(settings);
            }
        }

        static IEnumerator Render(AvatarPresetUploaderWindow window)
        {
            window.Repaint();
            yield return null;
            yield return null;
        }
    }
}
