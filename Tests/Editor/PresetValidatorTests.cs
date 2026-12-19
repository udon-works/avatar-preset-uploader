using UnityEditor;
using NUnit.Framework;
using UnityEngine;

namespace UdonWorks.AvatarPresetUploader.Tests
{
    public sealed class PresetValidatorTests
    {
        private AvatarPresetSettings settings;

        [SetUp]
        public void SetUp()
        {
            settings = ScriptableObject.CreateInstance<AvatarPresetSettings>();
            var one = new FeatureGroup { name = "Style", mode = GroupMode.ChooseOne };
            one.options.Add(new PresetOption { name = "A" });
            one.options.Add(new PresetOption { name = "B" });
            settings.groups.Add(one);
            var many = new FeatureGroup { name = "Extras", mode = GroupMode.MultipleAllowed };
            many.options.Add(new PresetOption { name = "Hat" });
            many.options.Add(new PresetOption { name = "Glasses" });
            settings.groups.Add(many);
            var always = new FeatureGroup { name = "Base", mode = GroupMode.AlwaysIncluded };
            always.options.Add(new PresetOption { name = "Base outfit" });
            settings.groups.Add(always);
            settings.presets.Add(new AvatarPreset { name = "Test" });
        }

        [TearDown]
        public void TearDown()
        {
            Undo.ClearUndo(settings);
            Object.DestroyImmediate(settings);
        }

        [TestCase(EventType.Layout, false)]
        [TestCase(EventType.Repaint, false)]
        [TestCase(EventType.MouseMove, false)]
        [TestCase(EventType.MouseUp, true)]
        [TestCase(EventType.KeyDown, true)]
        [TestCase(EventType.DragPerform, true)]
        public void UndoCaptureSkipsNonEditEvents(EventType eventType, bool expected)
        {
            Assert.That(AvatarPresetUploaderWindow.IsUndoInputEvent(eventType), Is.EqualTo(expected));
        }

        [Test]
        public void SettingsMutationsCanBeUndone()
        {
            Undo.IncrementCurrentGroup();
            Undo.RecordObject(settings, "Test settings edit");
            settings.presets[0].name = "Changed";
            Undo.FlushUndoRecordObjects();
            Undo.PerformUndo();
            Assert.That(settings.presets[0].name, Is.EqualTo("Test"));
        }

        [Test]
        public void ChooseOneAllowsZeroOrOneAndRejectsTwo()
        {
            var preset = settings.presets[0];
            Assert.That(PresetValidator.Validate(preset, settings).Exists(x => x.Contains("at most one")), Is.False);
            preset.selectedOptionIds.Add(settings.groups[0].options[0].id);
            Assert.That(PresetValidator.Validate(preset, settings).Exists(x => x.Contains("at most one")), Is.False);
            preset.selectedOptionIds.Add(settings.groups[0].options[1].id);
            Assert.That(PresetValidator.Validate(preset, settings).Exists(x => x.Contains("at most one")), Is.True);
        }

        [Test]
        public void MultipleOptionsCanBeSelectedTogether()
        {
            var preset = settings.presets[0];
            preset.selectedOptionIds.Add(settings.groups[1].options[0].id);
            preset.selectedOptionIds.Add(settings.groups[1].options[1].id);
            Assert.That(PresetValidator.Validate(preset, settings).Exists(x => x.Contains("at most one")), Is.False);
        }

        [Test]
        public void ExclusionRuleIncludesAlwaysOnOptions()
        {
            var alwaysId = settings.groups[2].options[0].id;
            var selectableId = settings.groups[1].options[0].id;
            settings.rules.Add(new ExclusionRule { name = "Base conflicts with hat", firstOptionId = alwaysId, secondOptionId = selectableId });
            settings.presets[0].selectedOptionIds.Add(selectableId);
            Assert.That(PresetValidator.Validate(settings.presets[0], settings).Exists(x => x.Contains("Base conflicts with hat")), Is.True);
        }

        [Test]
        public void SettingsSurviveUnitySerializationRoundTrip()
        {
            settings.presets[0].selectedOptionIds.Add(settings.groups[1].options[0].id);
            settings.queue.Add(new UploadQueueItem { presetId = settings.presets[0].id, platform = UploadPlatform.Android, status = "Queued (DEMO)" });
            var restored = ScriptableObject.CreateInstance<AvatarPresetSettings>();
            try
            {
                JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(settings), restored);
                Assert.That(restored.groups[1].options[0].id, Is.EqualTo(settings.groups[1].options[0].id));
                Assert.That(restored.presets[0].selectedOptionIds, Does.Contain(settings.groups[1].options[0].id));
                Assert.That(restored.queue[0].platform, Is.EqualTo(UploadPlatform.Android));
            }
            finally { Object.DestroyImmediate(restored); }
        }

        [Test]
        public void PresetNamesMustBeNonEmptyAndUniqueIgnoringCase()
        {
            settings.presets.Add(new AvatarPreset { name = " test " });
            var issues = PresetValidator.ValidatePresetNames(settings);
            Assert.That(issues.Exists(x => x.Contains("unique")), Is.True);
            settings.presets[1].name = " ";
            Assert.That(PresetValidator.ValidatePresetNames(settings).Exists(x => x.Contains("needs a name")), Is.True);
        }
    }
}
