using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using UnityEngine;

namespace UdonWorks.AvatarPresetUploader.Tests
{
    public sealed class CombinationPrototypeTests
    {
        AvatarPresetSettings settings;
        FeatureGroup choices;
        PresetOption a, b;

        [SetUp]
        public void SetUp()
        {
            settings = ScriptableObject.CreateInstance<AvatarPresetSettings>();
            choices = new FeatureGroup { name = "Style", mode = GroupMode.ChooseOne };
            a = new PresetOption { name = "Casual" }; b = new PresetOption { name = "Formal" };
            choices.options.Add(a); choices.options.Add(b); settings.groups.Add(choices);
        }

        [TearDown]
        public void TearDown() { Object.DestroyImmediate(settings); }

        [Test]
        public void ZeroGroupsProducesOneEmptyCombinationAndOneOptionProducesZeroOrOne()
        {
            settings.groups.Clear();
            Assert.That(CombinationEngine.Generate(settings).Count, Is.EqualTo(1));
            settings.groups.Add(new FeatureGroup { mode = GroupMode.ChooseOne, options = new List<PresetOption> { a } });
            Assert.That(CombinationEngine.Generate(settings).Count, Is.EqualTo(2));
        }

        [Test]
        public void MultiSelectGeneratesEverySubsetAndExclusionsRemoveInvalidRows()
        {
            settings.groups.Clear();
            var multi = new FeatureGroup { mode = GroupMode.MultipleAllowed };
            multi.options.Add(a); multi.options.Add(b); settings.groups.Add(multi);
            Assert.That(CombinationEngine.Generate(settings).Count, Is.EqualTo(4));
            settings.rules.Add(new ExclusionRule { firstOptionId = a.id, secondOptionId = b.id });
            Assert.That(CombinationEngine.Generate(settings).Count, Is.EqualTo(3));
        }

        [Test]
        public void CanonicalIdentityIgnoresNamesAndOrder()
        {
            choices.options.Remove(b);
            settings.groups.Add(new FeatureGroup { name = "Accessory", mode = GroupMode.ChooseOne, options = new List<PresetOption> { b } });
            CombinationEngine.Reconcile(settings);
            var identity = CombinationEngine.CanonicalId(new[] { a.id, b.id });
            Assert.That(settings.FindCombination(identity), Is.Not.Null);
            var originalKeys = settings.combinations.Select(x => x.id).OrderBy(x => x).ToArray();
            a.name = "renamed"; settings.groups.Reverse();
            CombinationEngine.Reconcile(settings);
            Assert.That(CombinationEngine.CanonicalId(new[] { b.id, a.id }), Is.EqualTo(identity));
            Assert.That(settings.combinations.Select(x => x.id).OrderBy(x => x).ToArray(), Is.EqualTo(originalKeys));
        }

        [Test]
        public void ReappearingCombinationIsPendingAndRecommendsPreviousDecision()
        {
            CombinationEngine.Reconcile(settings);
            var record = settings.FindCombination(CombinationEngine.CanonicalId(new[] { b.id }));
            record.decision = CombinationDecision.Disabled;
            record.lastConfirmedEnabled = false;
            record.blueprintId = "DEMO-history";
            record.nameOverride = "Historic look";
            settings.FindPlatform(record.id, UploadPlatform.Windows).upload = OperationStatus.Uploaded;
            choices.options.Remove(b);
            CombinationEngine.Reconcile(settings);
            Assert.That(record.wasPresent, Is.False);
            Assert.That(settings.obsoleteUploads.Count, Is.EqualTo(1));
            choices.options.Add(b);
            CombinationEngine.Reconcile(settings);
            Assert.That(record.wasPresent, Is.True);
            Assert.That(record.decision, Is.EqualTo(CombinationDecision.Pending));
            Assert.That(record.recommendedEnabled, Is.False);
            Assert.That(record.blueprintId, Is.EqualTo("DEMO-history"));
            Assert.That(record.historicalName, Is.EqualTo("Historic look"));
            choices.options.Remove(b);
            CombinationEngine.Reconcile(settings);
            choices.options.Add(b);
            CombinationEngine.Reconcile(settings);
            Assert.That(record.decision, Is.EqualTo(CombinationDecision.Pending));
            Assert.That(record.recommendedEnabled, Is.False);
        }

        [Test]
        public void PendingBulkActionsOnlyChangePendingRowsInSuppliedScope()
        {
            var pending = new CombinationRecord { decision = CombinationDecision.Pending, recommendedEnabled = false };
            var confirmed = new CombinationRecord { decision = CombinationDecision.Enabled, recommendedEnabled = true };
            var outsideFilteredScope = new CombinationRecord { decision = CombinationDecision.Pending, recommendedEnabled = true };
            DemoPipeline.ConfirmPending(new[] { pending, confirmed }, PendingAction.OppositeRecommendations);
            Assert.That(pending.decision, Is.EqualTo(CombinationDecision.Enabled));
            Assert.That(confirmed.decision, Is.EqualTo(CombinationDecision.Enabled));
            Assert.That(outsideFilteredScope.decision, Is.EqualTo(CombinationDecision.Pending));
            DemoPipeline.ConfirmPending(new[] { outsideFilteredScope }, PendingAction.DisableAll);
            Assert.That(outsideFilteredScope.decision, Is.EqualTo(CombinationDecision.Disabled));
        }

        [Test]
        public void PlatformSelectionsAreIndependentAndSuccessIsNotRepeatedOnQueue()
        {
            CombinationEngine.Reconcile(settings);
            var c = settings.combinations.First(); c.decision = CombinationDecision.Enabled;
            var windows = settings.FindPlatform(c.id, UploadPlatform.Windows);
            var android = settings.FindPlatform(c.id, UploadPlatform.Android);
            windows.selected = true; android.selected = false;
            DemoPipeline.Queue(settings, c);
            Assert.That(windows.build, Is.EqualTo(OperationStatus.Queued));
            Assert.That(android.build, Is.EqualTo(OperationStatus.NotStarted));
            windows.build = OperationStatus.Built; windows.upload = OperationStatus.Uploaded;
            DemoPipeline.Queue(settings, c);
            Assert.That(windows.upload, Is.EqualTo(OperationStatus.Uploaded));
        }

        [Test]
        public void UploadFailureRetryReusesSuccessfulBuildAndCompletes()
        {
            CombinationEngine.Reconcile(settings);
            var c = settings.combinations.First(); c.decision = CombinationDecision.Enabled;
            var state = settings.FindPlatform(c.id, UploadPlatform.Windows);
            state.injectUploadFailure = true;
            DemoPipeline.Queue(settings, c);
            DemoPipeline.Tick(settings, 3f);
            DemoPipeline.Tick(settings, 3f);
            DemoPipeline.Tick(settings, 3f);
            Assert.That(state.build, Is.EqualTo(OperationStatus.Built));
            Assert.That(state.upload, Is.EqualTo(OperationStatus.UploadFailed));
            Assert.That(state.error, Does.Contain("DEMO UPLOAD FAILURE"));
            var failedAttempt = state.attemptId;
            state.injectUploadFailure = false;
            DemoPipeline.Queue(settings, c);
            Assert.That(state.attempts.Count, Is.EqualTo(1));
            Assert.That(state.attempts[0].attemptId, Is.EqualTo(failedAttempt));
            Assert.That(state.attempts[0].upload, Is.EqualTo(OperationStatus.UploadFailed));
            DemoPipeline.Tick(settings, 3f); DemoPipeline.Tick(settings, 3f);
            Assert.That(state.upload, Is.EqualTo(OperationStatus.Verifying));
            DemoPipeline.Tick(settings, 3f);
            Assert.That(state.build, Is.EqualTo(OperationStatus.Built));
            Assert.That(state.upload, Is.EqualTo(OperationStatus.Uploaded));
            Assert.That(state.selected, Is.False);
        }

        [Test]
        public void BuildFailureAndCancellationRemainRetryable()
        {
            CombinationEngine.Reconcile(settings);
            var c = settings.combinations.First(); c.decision = CombinationDecision.Enabled;
            var state = settings.FindPlatform(c.id, UploadPlatform.Windows);
            state.injectBuildFailure = true; DemoPipeline.Queue(settings, c); DemoPipeline.Tick(settings, 3f);
            Assert.That(state.build, Is.EqualTo(OperationStatus.BuildFailed));
            state.injectBuildFailure = false; DemoPipeline.Queue(settings, c);
            Assert.That(state.build, Is.EqualTo(OperationStatus.Queued));
            DemoPipeline.Tick(settings, .1f); DemoPipeline.Cancel(settings);
            Assert.That(state.upload, Is.EqualTo(OperationStatus.Canceled));
        }

        [Test]
        public void RestartRecoveryResumesInProgressAndPreservesSuccessfulOperations()
        {
            settings.platforms.Add(new PlatformRecord { combinationId = "c", platform = UploadPlatform.Windows, build = OperationStatus.Building });
            settings.platforms.Add(new PlatformRecord { combinationId = "c", platform = UploadPlatform.Android, build = OperationStatus.Built, upload = OperationStatus.Uploading });
            settings.platforms.Add(new PlatformRecord { combinationId = "c", platform = UploadPlatform.IOS, build = OperationStatus.Built, upload = OperationStatus.Uploaded });
            var restored = ScriptableObject.CreateInstance<AvatarPresetSettings>();
            try
            {
                JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(settings), restored);
                DemoPipeline.RecoverInterrupted(restored);
                Assert.That(restored.platforms[0].build, Is.EqualTo(OperationStatus.Queued));
                Assert.That(restored.platforms[1].upload, Is.EqualTo(OperationStatus.Queued));
                Assert.That(restored.platforms[2].upload, Is.EqualTo(OperationStatus.Uploaded));
            }
            finally { Object.DestroyImmediate(restored); }
        }

        [Test]
        public void ThumbnailCacheCreatesOnDemandAndDestroysTextures()
        {
            var cache = new CombinationThumbnailCache();
            var first = cache.Get("visible-card");
            Assert.That(cache.Count, Is.EqualTo(1));
            Assert.That(cache.Get("visible-card"), Is.SameAs(first));
            cache.Dispose();
            Assert.That(cache.Count, Is.Zero);
            Assert.That(first == null, Is.True);
        }

        [Test]
        public void SettingsSerializationRetainsCombinationIdentityAndPipelineState()
        {
            CombinationEngine.Reconcile(settings);
            var c = settings.combinations.First();
            settings.FindPlatform(c.id, UploadPlatform.Android).upload = OperationStatus.UploadFailed;
            var restored = ScriptableObject.CreateInstance<AvatarPresetSettings>();
            try
            {
                JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(settings), restored);
                Assert.That(restored.FindCombination(c.id), Is.Not.Null);
                Assert.That(restored.FindPlatform(c.id, UploadPlatform.Android).upload, Is.EqualTo(OperationStatus.UploadFailed));
            }
            finally { Object.DestroyImmediate(restored); }
        }
    }
}
