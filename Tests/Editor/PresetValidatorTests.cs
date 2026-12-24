using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using NUnit.Framework;
using UnityEngine.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace UdonWorks.AvatarPresetUploader.Tests
{
    public sealed class CombinationPrototypeTests
    {
        private const string BaselineSceneGuid = "d6e5c9a7ac4c46c6b8654bfe82efb722";
        AvatarPresetSettings settings;
        FeatureGroup choices;
        PresetOption a, b;

        private static Scene OpenTestScene(string assetName, out string sceneAssetPath)
        {
            string baselinePath = AssetDatabase.GUIDToAssetPath(BaselineSceneGuid);
            Assert.That(baselinePath, Is.Not.Empty, "The saved test baseline Scene fixture must be imported.");
            sceneAssetPath = AssetDatabase.GenerateUniqueAssetPath("Assets/__APU_" + assetName + ".unity");
            Scene scene = default(Scene);
            try
            {
                Assert.That(AssetDatabase.CopyAsset(baselinePath, sceneAssetPath), Is.True,
                    "Could not create the test-owned copy of the saved baseline Scene.");
                scene = EditorSceneManager.OpenScene(sceneAssetPath, OpenSceneMode.Additive);
                Assert.That(scene.IsValid() && scene.isLoaded, Is.True,
                    "Could not open the test-owned saved Scene additively.");
                Assert.That(scene.path, Is.EqualTo(sceneAssetPath));
                Assert.That(scene.isDirty, Is.False, "The saved baseline Scene must begin clean.");
                return scene;
            }
            catch
            {
                if (scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
                AssetDatabase.DeleteAsset(sceneAssetPath);
                sceneAssetPath = null;
                throw;
            }
        }

        private static void AssertProbeCallbacksIfObserved()
        {
            TestContext.Progress.WriteLine("Preview clone callbacks observed in EditMode: Awake=" +
                PreviewCloneLifecycleProbe.awakeCount + ", OnEnable=" + PreviewCloneLifecycleProbe.onEnableCount +
                ", OnDisable=" + PreviewCloneLifecycleProbe.onDisableCount + ".");
            if (PreviewCloneLifecycleProbe.callbackCount == 0) return;
            Assert.That(PreviewCloneLifecycleProbe.callbacksUsedExpectedScene, Is.True,
                "Any observed Awake/OnEnable/OnDisable callback must run in the clone's final Preview Scene.");
            Assert.That(PreviewCloneLifecycleProbe.callbacksPreservedSourceState, Is.True,
                "Any observed callback must leave the source Scene dirty state and root count unchanged.");
        }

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
            Assert.That(settings.deletions.Count(x => x.combinationId == record.id), Is.EqualTo(1));
            var removedDeletion = settings.deletions.Single(x => x.combinationId == record.id);
            Assert.That(removedDeletion.reason, Is.EqualTo(DeletionReason.CombinationRemoved));
            Assert.That(removedDeletion.selected, Is.False, "A disappeared combination starts with deletion unselected.");
            choices.options.Add(b);
            CombinationEngine.Reconcile(settings);
            Assert.That(record.wasPresent, Is.True);
            Assert.That(record.decision, Is.EqualTo(CombinationDecision.Pending));
            Assert.That(PublishMatrixProjection.BuildSelectionRows(settings).Any(x => x.isDeletion && x.combinationId == record.id), Is.False,
                "Pending combinations never produce deletion rows.");
            Assert.That(record.recommendedEnabled, Is.False);
            Assert.That(record.confirmedBefore, Is.True);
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
        public void HistoricalDisplayNameIsCapturedBeforeRemovingItsOption()
        {
            CombinationEngine.Reconcile(settings);
            var record = settings.FindCombination(CombinationEngine.CanonicalId(new[] { b.id }));
            settings.FindPlatform(record.id, UploadPlatform.Windows).upload = OperationStatus.Uploaded;
            var historicalNames = CombinationEngine.CaptureHistoricalNames(settings);
            choices.options.Remove(b);
            CombinationEngine.Reconcile(settings);
            CombinationEngine.RestoreHistoricalNames(settings, historicalNames);
            Assert.That(record.wasPresent, Is.False);
            Assert.That(record.historicalName, Is.EqualTo("Formal"));
            Assert.That(settings.deletions.Single(x => x.combinationId == record.id).historicalName, Is.EqualTo("Formal"));
        }

        [Test]
        public void PendingBulkActionsOnlyChangePendingRowsInSuppliedScope()
        {
            var pending = new CombinationRecord { wasPresent = true, decision = CombinationDecision.Pending, recommendedEnabled = false };
            var confirmed = new CombinationRecord { wasPresent = true, decision = CombinationDecision.Enabled, recommendedEnabled = true };
            var outsideFilteredScope = new CombinationRecord { wasPresent = true, decision = CombinationDecision.Pending, recommendedEnabled = true };
            DemoPipeline.ConfirmPending(new[] { pending, confirmed }, PendingAction.Recommendations);
            Assert.That(pending.decision, Is.EqualTo(CombinationDecision.Disabled));
            Assert.That(confirmed.decision, Is.EqualTo(CombinationDecision.Enabled));
            Assert.That(outsideFilteredScope.decision, Is.EqualTo(CombinationDecision.Pending));
            DemoPipeline.ConfirmPending(new[] { outsideFilteredScope }, PendingAction.DisableAll);
            Assert.That(outsideFilteredScope.decision, Is.EqualTo(CombinationDecision.Disabled));
        }

        [Test]
        public void OptionFiltersCombineIncludedOptionsAndExclusionsWithinGroups()
        {
            settings.filterMode = CombinationFilterMode.FilterByOptions;
            settings.groups.Clear();
            var group = new FeatureGroup { id = "style", name = "Style", mode = GroupMode.MultipleAllowed, options = new List<PresetOption> { a, b } };
            var third = new PresetOption { id = "c", name = "Bright" }; group.options.Add(third); settings.groups.Add(group);
            settings.combinations = new List<CombinationRecord>
            {
                new CombinationRecord { id = "ab", wasPresent = true, optionIds = new List<string> { a.id, b.id } },
                new CombinationRecord { id = "ac", wasPresent = true, optionIds = new List<string> { a.id, third.id } },
                new CombinationRecord { id = "bc", wasPresent = true, optionIds = new List<string> { b.id, third.id } },
                new CombinationRecord { id = "none", wasPresent = true }
            };
            settings.optionFilters.Add(new OptionFilterState { optionId = a.id, choice = FilterChoice.Include });
            settings.optionFilters.Add(new OptionFilterState { optionId = b.id, choice = FilterChoice.Include });
            settings.optionFilters.Add(new OptionFilterState { optionId = third.id, choice = FilterChoice.Exclude });
            Assert.That(CombinationFilterEngine.Filter(settings).Select(x => x.id), Is.EquivalentTo(new[] { "ab" }), "Include defaults to Match any, while every exclusion is negated.");
            settings.groupMatches.Add(new GroupMatchState { groupId = group.id, matchAll = true });
            Assert.That(CombinationFilterEngine.Filter(settings).Select(x => x.id), Is.EquivalentTo(new[] { "ab" }), "Match all requires both included options.");
            settings.optionFilters.Find(x => x.optionId == b.id).choice = FilterChoice.Ignore;
            Assert.That(CombinationFilterEngine.Filter(settings).Select(x => x.id), Is.EquivalentTo(new[] { "ab" }), "Ignore is neutral; the excluded option still rejects combinations containing it.");
            settings.optionFilters.Find(x => x.optionId == a.id).choice = FilterChoice.Ignore;
            Assert.That(CombinationFilterEngine.Filter(settings).Select(x => x.id), Is.EquivalentTo(new[] { "ab", "none" }), "A group with exclusions alone applies only those exclusions.");
        }

        [Test]
        public void OptionGroupsAreAndedAndChooseOneAlwaysUsesAny()
        {
            settings.filterMode = CombinationFilterMode.FilterByOptions;
            settings.groups.Clear(); settings.optionFilters.Clear(); settings.groupMatches.Clear();
            var left = new FeatureGroup { id = "left", mode = GroupMode.MultipleAllowed, options = new List<PresetOption> { a, b } };
            var rightOption = new PresetOption { id = "r", name = "Right" };
            var right = new FeatureGroup { id = "right", mode = GroupMode.ChooseOne, options = new List<PresetOption> { rightOption } };
            settings.groups.Add(left); settings.groups.Add(right);
            settings.combinations = new List<CombinationRecord>
            {
                new CombinationRecord { id = "both", wasPresent = true, optionIds = new List<string> { a.id, rightOption.id } },
                new CombinationRecord { id = "left", wasPresent = true, optionIds = new List<string> { a.id } },
                new CombinationRecord { id = "right", wasPresent = true, optionIds = new List<string> { rightOption.id } }
            };
            settings.optionFilters.Add(new OptionFilterState { optionId = a.id, choice = FilterChoice.Include });
            settings.optionFilters.Add(new OptionFilterState { optionId = rightOption.id, choice = FilterChoice.Include });
            Assert.That(CombinationFilterEngine.Filter(settings).Select(x => x.id), Is.EquivalentTo(new[] { "both" }));
        }

        [Test]
        public void SearchAndOptionModesAreExclusiveAndPreserveCriteria()
        {
            settings.combinations = new List<CombinationRecord>
            {
                new CombinationRecord { id = "a", wasPresent = true, optionIds = new List<string> { a.id }, nameOverride = "Casual" },
                new CombinationRecord { id = "b", wasPresent = true, optionIds = new List<string> { b.id }, nameOverride = "Formal" }
            };
            settings.search = "Casual"; settings.optionFilters.Add(new OptionFilterState { optionId = b.id, choice = FilterChoice.Include });
            settings.filterMode = CombinationFilterMode.SearchByName;
            Assert.That(CombinationFilterEngine.Filter(settings).Select(x => x.id), Is.EqualTo(new[] { "a" }));
            settings.filterMode = CombinationFilterMode.FilterByOptions;
            Assert.That(CombinationFilterEngine.Filter(settings).Select(x => x.id), Is.EqualTo(new[] { "b" }));
            Assert.That(settings.search, Is.EqualTo("Casual")); Assert.That(settings.optionFilters.Single().choice, Is.EqualTo(FilterChoice.Include));
        }

        [Test]
        public void ExplicitCardDeselectionSurvivesReconcileUntilAnotherCardIsSelected()
        {
            CombinationEngine.Reconcile(settings);
            var firstId = settings.combinations.First(x => x.wasPresent).id;
            settings.SelectCombination(firstId);
            settings.ClearCombinationSelection();
            CombinationEngine.Reconcile(settings);
            Assert.That(settings.selectedCombinationId, Is.Empty);
            Assert.That(settings.selectionClearedExplicitly, Is.True);

            settings.SelectCombination(firstId);
            CombinationEngine.Reconcile(settings);
            Assert.That(settings.selectedCombinationId, Is.EqualTo(firstId));
            Assert.That(settings.selectionClearedExplicitly, Is.False);
        }

        [Test]
        public void NameCanResetToAutomaticAndCompositionIgnoresOverride()
        {
            var combination = new CombinationRecord { id = "composition", wasPresent = true, optionIds = new List<string> { a.id }, nameOverride = "Custom label" };
            string composition = settings.FeatureComposition(combination);
            Assert.That(composition, Does.Contain("ON: Style / Casual"));
            Assert.That(composition, Does.Contain("OFF: Style / Formal"));
            Assert.That(settings.DisplayName(combination), Is.EqualTo("Custom label"));
            AvatarPresetSettings.ResetNameToAutomatic(combination);
            Assert.That(combination.nameOverride, Is.Empty);
            Assert.That(settings.DisplayName(combination), Is.EqualTo("Casual"));
            Assert.That(settings.FeatureComposition(combination), Is.EqualTo(composition));
        }

        [Test]
        public void AutomaticEmptyCombinationUsesNoneWhileCustomAndHistoricalNoneNamesRemainExplicit()
        {
            var automatic = new CombinationRecord { id = "comb-empty", wasPresent = true };
            Assert.That(settings.DisplayName(automatic), Is.EqualTo("None"));
            Assert.That(AvatarPresetSettings.IsAutomaticEmptyCombinationName(automatic), Is.True);
            settings.combinations.Add(automatic);
            Assert.That(CombinationEngine.CaptureHistoricalNames(settings).ContainsKey(automatic.id), Is.False);
            automatic.nameOverride = "None";
            Assert.That(settings.DisplayName(automatic), Is.EqualTo("None"));
            Assert.That(AvatarPresetSettings.IsAutomaticEmptyCombinationName(automatic), Is.False);
            Assert.That(CombinationEngine.CaptureHistoricalNames(settings)[automatic.id], Is.EqualTo("None"));

            var historical = new CombinationRecord
            {
                id = "historic-none", wasPresent = false, historicalName = "None",
                optionIds = new List<string> { a.id }
            };
            Assert.That(settings.DisplayName(historical), Is.EqualTo("None"));
            Assert.That(historical.id, Is.EqualTo("historic-none"));
        }

        [Test]
        public void ReconcilePreservesExplicitNoneNameAndIdentityInHistoricalRecord()
        {
            settings.combinations.Add(new CombinationRecord
            {
                id = "historic-custom-none", optionIds = new List<string> { a.id },
                nameOverride = "None", wasPresent = true, blueprintId = "stable-blueprint"
            });
            settings.groups.Clear();
            CombinationEngine.Reconcile(settings);
            var historic = settings.FindCombination("historic-custom-none");
            Assert.That(historic.wasPresent, Is.False);
            Assert.That(historic.historicalName, Is.EqualTo("None"));
            Assert.That(historic.nameOverride, Is.EqualTo("None"));
            Assert.That(historic.blueprintId, Is.EqualTo("stable-blueprint"));
            Assert.That(settings.DisplayName(historic), Is.EqualTo("None"));
            Assert.That(settings.FindCombination("comb-empty"), Is.Not.Null);
            Assert.That(settings.DisplayName(settings.FindCombination("comb-empty")), Is.EqualTo("None"));
        }

        [Test]
        public void CombinationNameOverrideAndResetSupportUndoAndRedo()
        {
            var combination = new CombinationRecord { id = "undo-name", wasPresent = true };
            settings.combinations.Add(combination);
            Undo.ClearAll();
            try
            {
                Undo.RecordObject(settings, "Rename combination");
                combination.nameOverride = "Custom look";
                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                Assert.That(combination.nameOverride, Is.Empty);
                Undo.PerformRedo();
                Assert.That(combination.nameOverride, Is.EqualTo("Custom look"));

                Undo.RecordObject(settings, "Reset combination name");
                AvatarPresetSettings.ResetNameToAutomatic(combination);
                Undo.FlushUndoRecordObjects();
                Assert.That(combination.nameOverride, Is.Empty);
                Undo.PerformUndo();
                Assert.That(combination.nameOverride, Is.EqualTo("Custom look"));
                Undo.PerformRedo();
                Assert.That(combination.nameOverride, Is.Empty);
            }
            finally { Undo.ClearAll(); }
        }

        [Test]
        public void ConfigureCommitsPreserveIdentityHistoryAndNeverStartPipelineWork()
        {
            CombinationEngine.Reconcile(settings);
            var stable = settings.combinations.Single(x => x.optionIds.SequenceEqual(new[] { a.id }));
            stable.decision = CombinationDecision.Enabled;
            stable.lastConfirmedEnabled = true;
            stable.nameOverride = "Stable custom name";
            string stableId = stable.id;
            string stableBlueprint = stable.blueprintId;
            Undo.ClearAll();
            try
            {
                var extra = new PresetOption { name = "Bright" };
                ConfigureEditorActions.Commit(settings, "Add option", () => choices.options.Add(extra));
                Assert.That(settings.FindCombination(stableId).decision, Is.EqualTo(CombinationDecision.Enabled));
                Assert.That(settings.FindCombination(stableId).blueprintId, Is.EqualTo(stableBlueprint));
                Assert.That(settings.FindCombination(stableId).nameOverride, Is.EqualTo("Stable custom name"));

                ConfigureEditorActions.Commit(settings, "Change selection mode", () => choices.mode = GroupMode.MultipleAllowed);
                Assert.That(settings.FindCombination(stableId).wasPresent, Is.True);
                var disappearing = settings.combinations.Single(x => x.optionIds.Count == 2 && x.optionIds.Contains(a.id) && x.optionIds.Contains(b.id));
                disappearing.nameOverride = "Historic pair";
                string disappearingId = disappearing.id;
                string disappearingBlueprint = disappearing.blueprintId;
                ConfigureEditorActions.Commit(settings, "Add exclusion", () => settings.rules.Add(new ExclusionRule { firstOptionId = a.id, secondOptionId = b.id }));
                Assert.That(settings.FindCombination(CombinationEngine.CanonicalId(new[] { a.id, b.id })).wasPresent, Is.False);
                Assert.That(settings.FindCombination(disappearingId).historicalName, Is.EqualTo("Historic pair"));
                Assert.That(settings.FindCombination(disappearingId).blueprintId, Is.EqualTo(disappearingBlueprint));

                ConfigureEditorActions.Commit(settings, "Rename option", () => b.name = "Formal wear");
                Assert.That(settings.DisplayName(settings.FindCombination(disappearingId)), Is.EqualTo("Historic pair"), "Disappeared combinations retain their historical name.");
                ConfigureEditorActions.Commit(settings, "Reorder option", () => ConfigureEditorActions.Move(choices.options, 0, 2));
                Assert.That(choices.options[2].id, Is.EqualTo(a.id));
                ConfigureEditorActions.Commit(settings, "Reorder option", () => ConfigureEditorActions.Move(choices.options, 2, 0));

                var addedGroup = new FeatureGroup { name = "Accessory", options = new List<PresetOption> { new PresetOption { name = "Hat" } } };
                ConfigureEditorActions.Commit(settings, "Add group", () => settings.groups.Add(addedGroup));
                ConfigureEditorActions.Commit(settings, "Reorder group", () => ConfigureEditorActions.Move(settings.groups, 1, 0));
                Assert.That(settings.groups[0].id, Is.EqualTo(addedGroup.id));
                ConfigureEditorActions.Commit(settings, "Remove group", () => settings.groups.Remove(addedGroup));
                Assert.That(settings.FindGroup(addedGroup.id), Is.Null);

                var target = new GameObject("Configure test target");
                try
                {
                    ConfigureEditorActions.Commit(settings, "Add target", () => a.targetIds.Add(""));
                    ConfigureEditorActions.Commit(settings, "Set target", () =>
                    {
                        string reason;
                        Assert.That(settings.SetOptionTarget(a, 0, target, out reason), Is.True, reason);
                    });
                    Assert.That(a.targetIds[0], Is.Empty, "An unsaved scene target must not write a misleading GlobalObjectId.");
                    Assert.That(settings.GetOptionTarget(a, 0), Is.SameAs(target));
                    Assert.That(DemoPipeline.HasWork(settings), Is.False);
                }
                finally { Object.DestroyImmediate(target); }
            }
            finally { Undo.ClearAll(); }
        }

        [Test]
        public void ConfigureRemovalCanBeUndoneAndRedoneWithoutLosingBlueprintIdentity()
        {
            CombinationEngine.Reconcile(settings);
            var removedOptionCombination = settings.combinations.Single(x => x.optionIds.SequenceEqual(new[] { b.id }));
            string combinationId = removedOptionCombination.id;
            string blueprintId = removedOptionCombination.blueprintId;
            Undo.ClearAll();
            try
            {
                ConfigureEditorActions.Commit(settings, "Remove option", () => choices.options.Remove(b));
                Undo.FlushUndoRecordObjects();
                Assert.That(removedOptionCombination.wasPresent, Is.False);
                Undo.PerformUndo();
                CombinationEngine.Reconcile(settings);
                Assert.That(choices.options.Any(x => x.id == b.id), Is.True);
                Assert.That(settings.FindCombination(combinationId).wasPresent, Is.True);
                Assert.That(settings.FindCombination(combinationId).blueprintId, Is.EqualTo(blueprintId));
                Undo.PerformRedo();
                CombinationEngine.Reconcile(settings);
                Assert.That(choices.options.Any(x => x.id == b.id), Is.False);
                Assert.That(settings.FindCombination(combinationId).wasPresent, Is.False);
                Assert.That(settings.FindCombination(combinationId).blueprintId, Is.EqualTo(blueprintId));
            }
            finally { Undo.ClearAll(); }
        }

        [Test]
        public void ConfigureReorderingCanBeUndoneAndRedoneWithoutChangingStableIdentity()
        {
            var accessory = new FeatureGroup { name = "Accessory", options = new List<PresetOption> { new PresetOption { name = "Hat" } } };
            settings.groups.Add(accessory);
            CombinationEngine.Reconcile(settings);
            var stable = settings.combinations.Single(x => x.optionIds.SequenceEqual(new[] { a.id }));
            stable.decision = CombinationDecision.Enabled;
            stable.lastConfirmedEnabled = true;
            stable.nameOverride = "Stable avatar";
            string combinationId = stable.id;
            string blueprintId = stable.blueprintId;
            string styleId = choices.id;
            string accessoryId = accessory.id;
            Undo.ClearAll();
            try
            {
                var optionView = new List<PresetOption>(choices.options);
                ConfigureEditorActions.Move(optionView, 0, 1);
                Assert.That(choices.options.Select(option => option.id), Is.EqualTo(new[] { a.id, b.id }),
                    "The ReorderableList view can move before the settings model is committed.");
                Undo.IncrementCurrentGroup();
                ConfigureEditorActions.Commit(settings, "Reorder options", () => ConfigureEditorActions.Move(choices.options, 0, 1));
                Undo.FlushUndoRecordObjects();
                Assert.That(choices.options.Select(option => option.id), Is.EqualTo(new[] { b.id, a.id }));
                var groupView = new List<FeatureGroup>(settings.groups);
                ConfigureEditorActions.Move(groupView, 0, 1);
                Assert.That(settings.groups.Select(group => group.id), Is.EqualTo(new[] { styleId, accessoryId }),
                    "The group view can move before the settings model is committed.");
                Undo.IncrementCurrentGroup();
                ConfigureEditorActions.Commit(settings, "Reorder groups", () => ConfigureEditorActions.Move(settings.groups, 0, 1));
                Undo.FlushUndoRecordObjects();
                Assert.That(settings.groups.Select(group => group.id), Is.EqualTo(new[] { accessoryId, styleId }));

                Undo.PerformUndo();
                CombinationEngine.Reconcile(settings);
                Assert.That(settings.groups.Select(group => group.id), Is.EqualTo(new[] { styleId, accessoryId }));
                Undo.PerformUndo();
                CombinationEngine.Reconcile(settings);
                Assert.That(settings.FindGroup(styleId).options.Select(option => option.id), Is.EqualTo(new[] { a.id, b.id }));
                Assert.That(settings.FindCombination(combinationId).decision, Is.EqualTo(CombinationDecision.Enabled));
                Assert.That(settings.FindCombination(combinationId).blueprintId, Is.EqualTo(blueprintId));
                Assert.That(settings.FindCombination(combinationId).nameOverride, Is.EqualTo("Stable avatar"));

                Undo.PerformRedo();
                CombinationEngine.Reconcile(settings);
                Assert.That(settings.FindGroup(styleId).options.Select(option => option.id), Is.EqualTo(new[] { b.id, a.id }));
                Undo.PerformRedo();
                CombinationEngine.Reconcile(settings);
                Assert.That(settings.groups.Select(group => group.id), Is.EqualTo(new[] { accessoryId, styleId }));
                Assert.That(settings.FindCombination(combinationId).blueprintId, Is.EqualTo(blueprintId));
                Assert.That(DemoPipeline.HasWork(settings), Is.False);
            }
            finally { Undo.ClearAll(); }
        }

        [Test]
        public void ConfigureNestedListHeightsTrackFoldoutsAndTargetRows()
        {
            const float line = 18f;
            const float spacing = 2f;
            var noNotices = new List<float>();
            float collapsedOption = ConfigureListLayout.OptionHeight(line, spacing, 3, noNotices, 0, false);
            float expandedOption = ConfigureListLayout.OptionHeight(line, spacing, 3, noNotices, 0, true);
            Assert.That(collapsedOption, Is.EqualTo(line));
            Assert.That(expandedOption, Is.EqualTo(line + spacing + 3 * (line + spacing) + line + spacing));
            Assert.That(expandedOption, Is.GreaterThan(collapsedOption));
            float oneTargetOption = ConfigureListLayout.OptionHeight(line, spacing, 1, noNotices, 0, true);
            Assert.That(expandedOption - oneTargetOption, Is.EqualTo(2 * (line + spacing)));

            float collapsedGroup = ConfigureListLayout.GroupHeight(line, spacing, expandedOption, false);
            float expandedGroup = ConfigureListLayout.GroupHeight(line, spacing, expandedOption, true);
            Assert.That(collapsedGroup, Is.EqualTo(line + ConfigureListLayout.GroupVerticalInset * 2f));
            Assert.That(expandedGroup, Is.EqualTo(line + spacing + expandedOption + spacing + line + ConfigureListLayout.GroupVerticalInset * 2f));
            Assert.That(expandedGroup, Is.GreaterThan(collapsedGroup));
            float noticeHeight = 34f;
            Assert.That(ConfigureListLayout.OptionHeight(line, spacing, 1, new List<float> { noticeHeight }, 1, true),
                Is.EqualTo(oneTargetOption + noticeHeight + spacing + line + spacing),
                "Wrapped reference feedback and its Clear control occupy separate measured rows.");
            float narrowWidth = ConfigureListLayout.TargetNoticeWidth(590f);
            float wideWidth = ConfigureListLayout.TargetNoticeWidth(1190f);
            var missing = new ObjectReferenceNotice(ObjectReferenceState.Missing,
                "The target object is missing. Select another object or clear the field.", MessageType.Warning, true);
            var testHelpBoxStyle = new GUIStyle { wordWrap = true };
            float narrowNoticeHeight = ObjectReferencePresentation.HelpBoxHeight(missing, narrowWidth, testHelpBoxStyle);
            float wideNoticeHeight = ObjectReferencePresentation.HelpBoxHeight(missing, wideWidth, testHelpBoxStyle);
            Assert.That(narrowNoticeHeight, Is.GreaterThan(0f));
            Assert.That(narrowNoticeHeight, Is.GreaterThanOrEqualTo(wideNoticeHeight));
        }

        [Test]
        public void ReferencePresentationDistinguishesNoneMissingValidAndClearUndo()
        {
            var emptyOption = new PresetOption { name = "Empty target" };
            emptyOption.targetIds.Add("");
            emptyOption.targetIds.Add("");
            choices.options.Add(emptyOption);
            Assert.That(ObjectReferencePresentation.Source(settings).state, Is.EqualTo(ObjectReferenceState.None));
            Assert.That(ObjectReferencePresentation.Target(settings, emptyOption, 0).state, Is.EqualTo(ObjectReferenceState.None));
            Assert.That(ObjectReferencePresentation.FieldLabel(ObjectReferencePresentation.Target(settings, emptyOption, 1), null), Is.EqualTo("None"));
            Assert.That(ObjectReferencePresentation.Target(settings, emptyOption, 1).visible, Is.False,
                "An intentionally empty target has no warning or information message.");

            const string unresolvedId = "GlobalObjectId_V1-1-00000000000000000000000000000000-0-0";
            settings.avatarRootId = unresolvedId;
            emptyOption.targetIds[0] = unresolvedId;
            Assert.That(emptyOption.targetIds[1], Is.Empty, "The host fixture's second target remains intentionally empty.");
            var missingSource = ObjectReferencePresentation.Source(settings);
            var missingTarget = ObjectReferencePresentation.Target(settings, emptyOption, 0);
            Assert.That(missingSource.state, Is.EqualTo(ObjectReferenceState.Missing));
            Assert.That(missingSource.message, Is.EqualTo("The source avatar is missing. Select another avatar or clear the field."));
            Assert.That(missingSource.visible, Is.True);
            Assert.That(missingTarget.state, Is.EqualTo(ObjectReferenceState.Missing));
            Assert.That(missingTarget.message, Is.EqualTo("The target object is missing. Select another object or clear the field."));
            Assert.That(missingTarget.visible, Is.True);
            Assert.That(missingSource.canClear && missingTarget.canClear, Is.True);
            Assert.That(ObjectReferencePresentation.FieldLabel(missingSource, null), Is.EqualTo("Missing"));
            Assert.That(ObjectReferencePresentation.FieldLabel(missingTarget, null), Is.EqualTo("Missing"));
            var missingFieldRect = new Rect(20f, 30f, 100f, 18f);
            var missingLabelRect = ObjectReferencePresentation.MissingLabelRect(missingFieldRect);
            Assert.That(missingLabelRect.width, Is.LessThan(missingFieldRect.width), "The picker button area remains unobscured for reassignment.");
            Assert.That(missingLabelRect.xMax, Is.LessThan(missingFieldRect.xMax));
            Assert.That(ObjectReferencePresentation.Target(settings, emptyOption, 1).state, Is.EqualTo(ObjectReferenceState.None));
            Assert.That(ObjectReferencePresentation.FieldLabel(ObjectReferencePresentation.Target(settings, emptyOption, 1), null), Is.EqualTo("None"));
            Assert.That(settings.avatarRootId, Is.EqualTo(unresolvedId), "Missing saved identities remain intact until explicitly cleared.");
            Assert.That(emptyOption.targetIds[0], Is.EqualTo(unresolvedId));

            string prefabPath = AssetDatabase.GenerateUniqueAssetPath("Assets/__APU_ReferencePresentation.prefab");
            var prefabSource = new GameObject("Valid reference presentation test");
            try
            {
                var savedPrefab = PrefabUtility.SaveAsPrefabAsset(prefabSource, prefabPath);
                Assert.That(savedPrefab, Is.Not.Null);
                string validId = AvatarPresetSettings.GetObjectId(savedPrefab);
                settings.avatarRootId = validId;
                emptyOption.targetIds[0] = validId;
                Assert.That(ObjectReferencePresentation.Source(settings).state, Is.EqualTo(ObjectReferenceState.Valid));
                Assert.That(ObjectReferencePresentation.Target(settings, emptyOption, 0).state, Is.EqualTo(ObjectReferenceState.Valid));
                Assert.That(ObjectReferencePresentation.Target(settings, emptyOption, 1).state, Is.EqualTo(ObjectReferenceState.None));

                Undo.ClearAll();
                settings.avatarRootId = unresolvedId;
                emptyOption.targetIds[0] = unresolvedId;
                Undo.RecordObject(settings, "Clear missing references");
                Assert.That(settings.SetAvatarRoot(null, out _), Is.True);
                Assert.That(settings.SetOptionTarget(emptyOption, 0, null, out _), Is.True);
                Assert.That(ObjectReferencePresentation.Source(settings).state, Is.EqualTo(ObjectReferenceState.None));
                Assert.That(ObjectReferencePresentation.Target(settings, emptyOption, 0).state, Is.EqualTo(ObjectReferenceState.None));
                Assert.That(settings.avatarRootId, Is.Empty);
                Assert.That(emptyOption.targetIds[0], Is.Empty);
                Assert.That(emptyOption.targetIds[1], Is.Empty, "Clearing one missing target leaves the separate empty target intact.");
                Undo.FlushUndoRecordObjects();
                Undo.PerformUndo();
                Assert.That(ObjectReferencePresentation.Source(settings).state, Is.EqualTo(ObjectReferenceState.Missing));
                Assert.That(ObjectReferencePresentation.Target(settings, emptyOption, 0).state, Is.EqualTo(ObjectReferenceState.Missing));
                Assert.That(ObjectReferencePresentation.Target(settings, emptyOption, 1).state, Is.EqualTo(ObjectReferenceState.None));
            }
            finally
            {
                Undo.ClearAll();
                Object.DestroyImmediate(prefabSource);
                AssetDatabase.DeleteAsset(prefabPath);
            }
        }

        [Test]
        public void SavedSceneAndPrefabReferencesRoundTripThroughGlobalObjectIds()
        {
            string scenePath;
            var scene = OpenTestScene("ObjectIdScene", out scenePath);
            string prefabPath = AssetDatabase.GenerateUniqueAssetPath("Assets/__APU_ObjectIdPrefab.prefab");
            GameObject prefabSource = null;
            try
            {
                var sceneObject = new GameObject("Saved scene reference test");
                SceneManager.MoveGameObjectToScene(sceneObject, scene);
                Assert.That(EditorSceneManager.SaveScene(scene), Is.True);
                string sceneId = AvatarPresetSettings.GetObjectId(sceneObject);
                Assert.That(sceneId, Is.Not.Empty);
                Assert.That(AvatarPresetSettings.Resolve(sceneId) == sceneObject, Is.True);

                prefabSource = new GameObject("Saved prefab reference test");
                var savedPrefab = PrefabUtility.SaveAsPrefabAsset(prefabSource, prefabPath);
                Assert.That(savedPrefab, Is.Not.Null);
                string prefabId = AvatarPresetSettings.GetObjectId(savedPrefab);
                Assert.That(prefabId, Is.Not.Empty);
                Assert.That(AvatarPresetSettings.Resolve(prefabId) == savedPrefab, Is.True);
            }
            finally
            {
                if (prefabSource != null) Object.DestroyImmediate(prefabSource);
                if (scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
                AssetDatabase.DeleteAsset(scenePath);
                AssetDatabase.DeleteAsset(prefabPath);
            }
        }

        [Test]
        public void UnsavedSceneReferencesRemainSessionOnlyUndoAndPromoteAfterSceneSave()
        {
            var previousSetup = EditorSceneManager.GetSceneManagerSetup();
            Scene scene = default(Scene);
            AvatarPresetSettings localSettings = null;
            PresetOption localOption = null;
            string scenePath = AssetDatabase.GenerateUniqueAssetPath("Assets/__APU_TransientReference.unity");
            Exception testFailure = null;
            try
            {
                scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                localSettings = ScriptableObject.CreateInstance<AvatarPresetSettings>();
                var localGroup = new FeatureGroup { name = "Session-only references", mode = GroupMode.ChooseOne };
                localOption = new PresetOption { name = "Session-only target" };
                localOption.targetIds.Add("");
                localGroup.options.Add(localOption);
                localSettings.groups.Add(localGroup);

                var sceneObject = new GameObject("Session-only target");
                SceneManager.MoveGameObjectToScene(sceneObject, scene);
                string optionId = localOption.id;
                Undo.ClearAll();

                ConfigureEditorActions.Commit(localSettings, "Set session-only references", () =>
                {
                    Assert.That(localSettings.SetAvatarRoot(sceneObject, out _), Is.True);
                    Assert.That(localSettings.SetOptionTarget(localOption, 0, sceneObject, out _), Is.True);
                });
                Undo.FlushUndoRecordObjects();
                Assert.That(localSettings.avatarRootId, Is.Empty, "Unsaved scene references must not be serialized as GlobalObjectIds.");
                Assert.That(localOption.targetIds[0], Is.Empty);
                Assert.That(localSettings.AvatarRoot, Is.SameAs(sceneObject));
                Assert.That(localSettings.GetOptionTarget(localOption, 0), Is.SameAs(sceneObject));
                Assert.That(localSettings.HasTransientAvatarRoot, Is.True);
                Assert.That(localSettings.HasTransientOptionTarget(localOption, 0), Is.True);
                Assert.That(ObjectReferencePresentation.Source(localSettings).state, Is.EqualTo(ObjectReferenceState.SessionOnly));
                Assert.That(ObjectReferencePresentation.Target(localSettings, localOption, 0).state, Is.EqualTo(ObjectReferenceState.SessionOnly));

                Undo.PerformUndo();
                Assert.That(localSettings.AvatarRoot, Is.Null);
                Assert.That(localSettings.GetOptionTarget(localOption, 0), Is.Null);
                Assert.That(ObjectReferencePresentation.Source(localSettings).state, Is.EqualTo(ObjectReferenceState.None));
                Assert.That(ObjectReferencePresentation.Target(localSettings, localOption, 0).state, Is.EqualTo(ObjectReferenceState.None));
                Undo.PerformRedo();
                Assert.That(localSettings.AvatarRoot, Is.SameAs(sceneObject));
                Assert.That(localSettings.GetOptionTarget(localOption, 0), Is.SameAs(sceneObject));

                var lostObject = new GameObject("Lost transient reference test");
                SceneManager.MoveGameObjectToScene(lostObject, scene);
                Assert.That(localSettings.SetAvatarRoot(lostObject, out _), Is.True);
                Assert.That(localSettings.SetOptionTarget(localOption, 0, lostObject, out _), Is.True);
                Object.DestroyImmediate(lostObject);
                Assert.That(ObjectReferencePresentation.Source(localSettings).state, Is.EqualTo(ObjectReferenceState.LostSessionOnly));
                Assert.That(ObjectReferencePresentation.Target(localSettings, localOption, 0).state, Is.EqualTo(ObjectReferenceState.LostSessionOnly));
                Assert.That(localSettings.SetAvatarRoot(sceneObject, out _), Is.True);
                Assert.That(localSettings.SetOptionTarget(localOption, 0, sceneObject, out _), Is.True);

                Assert.That(EditorSceneManager.SaveScene(scene, scenePath), Is.True);
                Assert.That(localSettings.HasPromotableSceneReferences(scene), Is.True);
                Undo.RecordObject(localSettings, "Promote saved scene references");
                Assert.That(localSettings.PromoteSceneReferences(scene), Is.True);
                var promotedOption = localSettings.FindOption(optionId);
                Assert.That(localSettings.avatarRootId, Is.Not.Empty);
                Assert.That(promotedOption.targetIds[0], Is.Not.Empty);
                Assert.That(localSettings.AvatarRoot, Is.SameAs(sceneObject));
                Assert.That(localSettings.GetOptionTarget(promotedOption, 0), Is.SameAs(sceneObject));
                Assert.That(localSettings.HasTransientAvatarRoot, Is.False);
                Assert.That(localSettings.HasTransientOptionTarget(promotedOption, 0), Is.False);
                Assert.That(ObjectReferencePresentation.Source(localSettings).state, Is.EqualTo(ObjectReferenceState.Valid));
                Assert.That(ObjectReferencePresentation.Target(localSettings, promotedOption, 0).state, Is.EqualTo(ObjectReferenceState.Valid));
            }
            catch (Exception exception)
            {
                testFailure = exception;
                throw;
            }
            finally
            {
                Exception cleanupFailure = null;
                Action<Action> cleanup = operation =>
                {
                    try { operation(); }
                    catch (Exception exception)
                    {
                        cleanupFailure = cleanupFailure == null
                            ? exception
                            : new AggregateException(cleanupFailure, exception);
                    }
                };

                cleanup(() => Undo.ClearAll());
                cleanup(() =>
                {
                    if (scene.IsValid() && scene.isLoaded) EditorSceneManager.CloseScene(scene, true);
                });
                cleanup(() => AssetDatabase.DeleteAsset(scenePath));
                cleanup(() =>
                {
                    if (localSettings != null) Object.DestroyImmediate(localSettings);
                });
                cleanup(() =>
                {
                    if (previousSetup.Any(setup => setup.isLoaded))
                        EditorSceneManager.RestoreSceneManagerSetup(previousSetup);
                    else
                        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                });

                if (cleanupFailure != null)
                {
                    if (testFailure == null) throw cleanupFailure;
                    Debug.LogException(cleanupFailure);
                }
            }
        }

        [Test]
        public void InvalidTargetSlotPreservesExistingReferenceAndRenameCanBeUndone()
        {
            const string existingId = "GlobalObjectId_V1-1-00000000000000000000000000000000-0-0";
            CombinationEngine.Reconcile(settings);
            a.targetIds.Add(existingId);
            var selected = new GameObject("Invalid target selection test");
            try
            {
                string reason;
                Assert.That(settings.SetOptionTarget(a, 1, selected, out reason), Is.False);
                Assert.That(a.targetIds[0], Is.EqualTo(existingId));
                Assert.That(settings.HasUnresolvedOptionTarget(a, 0), Is.True);
                Assert.That(reason, Is.Not.Empty);

                string oldName = b.name;
                var combination = settings.combinations.Single(x => x.optionIds.SequenceEqual(new[] { b.id }));
                string combinationId = combination.id;
                string blueprintId = combination.blueprintId;
                Undo.ClearAll();
                ConfigureEditorActions.Commit(settings, "Rename option", () => b.name = "Renamed option");
                Undo.FlushUndoRecordObjects();
                Assert.That(settings.FindOption(b.id).name, Is.EqualTo("Renamed option"));
                Undo.PerformUndo();
                CombinationEngine.Reconcile(settings);
                Assert.That(settings.FindOption(b.id).name, Is.EqualTo(oldName));
                Assert.That(settings.FindCombination(combinationId).blueprintId, Is.EqualTo(blueprintId));
                Undo.PerformRedo();
                CombinationEngine.Reconcile(settings);
                Assert.That(settings.FindOption(b.id).name, Is.EqualTo("Renamed option"));
                Assert.That(settings.FindCombination(combinationId).blueprintId, Is.EqualTo(blueprintId));
                string clearReason;
                var currentOption = settings.FindOption(a.id);
                Assert.That(settings.SetOptionTarget(currentOption, 0, null, out clearReason), Is.True, clearReason);
                Assert.That(currentOption.targetIds[0], Is.Empty, "Explicit clear sets None and removes the unresolved warning.");
                Assert.That(settings.HasUnresolvedOptionTarget(currentOption, 0), Is.False);
            }
            finally { Undo.ClearAll(); Object.DestroyImmediate(selected); }
        }

        [Test]
        public void PendingRecommendationCanChangeWithoutConfirmingAndBulkUsesCurrentValue()
        {
            var pending = new CombinationRecord { id = "editable-recommendation", wasPresent = true, decision = CombinationDecision.Pending, recommendedEnabled = true };
            settings.combinations.Add(pending);
            Assert.That(AvatarPresetSettings.SetPendingRecommendation(pending, false), Is.True);
            Assert.That(pending.decision, Is.EqualTo(CombinationDecision.Pending));
            var result = DemoPipeline.ConfirmPendingSnapshot(settings, new[] { pending.id }, PendingAction.Recommendations);
            Assert.That(result.enabled, Is.Zero);
            Assert.That(result.disabled, Is.EqualTo(1));
            Assert.That(pending.decision, Is.EqualTo(CombinationDecision.Disabled));
            Assert.That(AvatarPresetSettings.SetPendingRecommendation(pending, true), Is.False, "Confirmed decisions are not recommendation controls.");
        }

        [TestCase(620f, 440f)]
        [TestCase(1200f, 800f)]
        public void PublishListKeepsFixedHeaderAndVirtualizedRows(float width, float height)
        {
            var rowViewport = PrototypeLayout.PublishRows(width, height);
            Assert.That(rowViewport.y, Is.EqualTo(38));
            Assert.That(rowViewport.yMax, Is.EqualTo(height));
            var heights = Enumerable.Repeat(68f, 500).ToArray();
            var visibleRows = PrototypeLayout.VisiblePublishRows(420, rowViewport.height, heights);
            Assert.That(visibleRows.x, Is.EqualTo(6));
            Assert.That(visibleRows.y, Is.EqualTo(Mathf.CeilToInt((420f + rowViewport.height) / 68f)));
            Assert.That(visibleRows.x, Is.InRange(0, 500));
            Assert.That(visibleRows.y, Is.InRange(visibleRows.x, 500));
            Assert.That(visibleRows.y - visibleRows.x, Is.LessThan(500), "Only rows intersecting the expanding table viewport are drawn.");
            Assert.That(PrototypeLayout.PublishRowTop(heights, visibleRows.x), Is.EqualTo(visibleRows.x * 68f));
        }

        [Test]
        public void DurableFilterAndPresentationStateSurvivesUnitySerialization()
        {
            settings.filterMode = CombinationFilterMode.FilterByOptions; settings.search = "kept"; settings.filtersExpanded = false; settings.filterPanePreferredWidthRatio = .37f; settings.selectionClearedExplicitly = true;
            settings.advancedFiltersExpanded = true; settings.advancedMatchingExpanded = true; settings.pendingReviewExpanded = false; settings.includePending = true;
            settings.pendingReviewHadItems = true; settings.observedPendingIds.Add("pending-id"); settings.uploadFilter = 2;
            settings.optionFilters.Add(new OptionFilterState { optionId = a.id, choice = FilterChoice.Exclude });
            settings.groupMatches.Add(new GroupMatchState { groupId = choices.id, matchAll = true });
            settings.expandedFilters.Add(choices.id); settings.decisionFilter = 2; settings.pendingHistoryFilter = 1;
            var restored = ScriptableObject.CreateInstance<AvatarPresetSettings>();
            try
            {
                EditorJsonUtility.FromJsonOverwrite(EditorJsonUtility.ToJson(settings), restored);
                Assert.That(restored.filterMode, Is.EqualTo(settings.filterMode)); Assert.That(restored.search, Is.EqualTo("kept"));
                Assert.That(restored.filtersExpanded, Is.False); Assert.That(restored.advancedFiltersExpanded, Is.True); Assert.That(restored.advancedMatchingExpanded, Is.True);
                Assert.That(restored.filterPanePreferredWidthRatio, Is.EqualTo(.37f).Within(.0001f));
                Assert.That(restored.pendingReviewExpanded, Is.False); Assert.That(restored.includePending, Is.True);
                Assert.That(restored.selectionClearedExplicitly, Is.True);
                Assert.That(restored.pendingReviewHadItems, Is.True); Assert.That(restored.observedPendingIds, Does.Contain("pending-id")); Assert.That(restored.uploadFilter, Is.EqualTo(2));
                Assert.That(restored.optionFilters.Single().choice, Is.EqualTo(FilterChoice.Exclude));
                Assert.That(restored.groupMatches.Single().matchAll, Is.True); Assert.That(restored.expandedFilters, Does.Contain(choices.id));
                Assert.That(restored.decisionFilter, Is.EqualTo(2)); Assert.That(restored.pendingHistoryFilter, Is.EqualTo(1));
            }
            finally { Object.DestroyImmediate(restored); }
        }

        [Test]
        public void ReconcileRemovesFilterStateForDeletedGroupsAndOptions()
        {
            settings.optionFilters.Add(new OptionFilterState { optionId = a.id, choice = FilterChoice.Exclude });
            settings.optionFilters.Add(new OptionFilterState { optionId = "removed-option", choice = FilterChoice.Include });
            settings.groupMatches.Add(new GroupMatchState { groupId = choices.id, matchAll = true });
            settings.groupMatches.Add(new GroupMatchState { groupId = "removed-group", matchAll = true });
            settings.expandedFilters.Add("removed-group");
            CombinationEngine.Reconcile(settings);
            Assert.That(settings.optionFilters.Select(x => x.optionId), Is.EqualTo(new[] { a.id }));
            Assert.That(settings.groupMatches.Select(x => x.groupId), Is.EqualTo(new[] { choices.id }));
            Assert.That(settings.expandedFilters, Does.Not.Contain("removed-group"));
        }

        [Test]
        public void PendingReviewIsDerivedFromSharedFiltersAndIncludePendingOnlyChangesRegularView()
        {
            settings.combinations = new List<CombinationRecord>
            {
                new CombinationRecord { id = "pending", wasPresent = true, decision = CombinationDecision.Pending },
                new CombinationRecord { id = "enabled", wasPresent = true, decision = CombinationDecision.Enabled },
                new CombinationRecord { id = "disabled", wasPresent = true, decision = CombinationDecision.Disabled }
            };
            var filtered = CombinationFilterEngine.Filter(settings);
            Assert.That(CombinationFilterEngine.PendingReview(filtered).Select(x => x.id), Is.EqualTo(new[] { "pending" }));
            Assert.That(CombinationFilterEngine.Regular(filtered, false).Select(x => x.id), Is.EquivalentTo(new[] { "enabled", "disabled" }));
            Assert.That(CombinationFilterEngine.Regular(filtered, true).Count, Is.EqualTo(3));
            settings.decisionFilter = (int)CombinationDecision.Enabled;
            Assert.That(CombinationFilterEngine.PendingReview(CombinationFilterEngine.Filter(settings)), Is.Empty);
        }

        [Test]
        public void PendingSectionExpandsForFirstOrNewItemsAndResetsAfterEmpty()
        {
            var first = new CombinationRecord { id = "first", wasPresent = true, decision = CombinationDecision.Pending };
            settings.combinations.Add(first); settings.pendingReviewExpanded = false;
            Assert.That(CombinationFilterEngine.UpdatePendingReviewPresentation(settings), Is.True);
            Assert.That(settings.pendingReviewExpanded, Is.True);
            settings.pendingReviewExpanded = false;
            Assert.That(CombinationFilterEngine.UpdatePendingReviewPresentation(settings), Is.False);
            Assert.That(settings.pendingReviewExpanded, Is.False, "A populated section keeps the user's collapsed preference.");
            first.decision = CombinationDecision.Enabled;
            CombinationFilterEngine.UpdatePendingReviewPresentation(settings);
            Assert.That(settings.pendingReviewHadItems, Is.False);
            var next = new CombinationRecord { id = "next", wasPresent = true, decision = CombinationDecision.Pending };
            settings.combinations.Add(next);
            CombinationFilterEngine.UpdatePendingReviewPresentation(settings);
            Assert.That(settings.pendingReviewExpanded, Is.True);
        }

        [Test]
        public void BulkPendingConfirmationUsesRecommendationsOrExplicitOverrideAndSkipsStaleRows()
        {
            var recommendedOn = new CombinationRecord { id = "on", wasPresent = true, decision = CombinationDecision.Pending, recommendedEnabled = true };
            var recommendedOff = new CombinationRecord { id = "off", wasPresent = true, decision = CombinationDecision.Pending, recommendedEnabled = false };
            var stale = new CombinationRecord { id = "confirmed", wasPresent = true, decision = CombinationDecision.Enabled, recommendedEnabled = false };
            var inactivePending = new CombinationRecord { id = "inactive", wasPresent = false, decision = CombinationDecision.Pending, recommendedEnabled = true };
            settings.combinations.AddRange(new[] { recommendedOn, recommendedOff, stale, inactivePending });
            var result = DemoPipeline.ConfirmPendingSnapshot(settings, new[] { "on", "off", "confirmed", "inactive", "missing" }, PendingAction.Recommendations);
            Assert.That(recommendedOn.decision, Is.EqualTo(CombinationDecision.Enabled)); Assert.That(recommendedOff.decision, Is.EqualTo(CombinationDecision.Disabled));
            Assert.That(stale.decision, Is.EqualTo(CombinationDecision.Enabled)); Assert.That(inactivePending.decision, Is.EqualTo(CombinationDecision.Pending));
            Assert.That(result.enabled, Is.EqualTo(1)); Assert.That(result.disabled, Is.EqualTo(1)); Assert.That(result.skipped, Is.EqualTo(3), "Missing, inactive, and already-confirmed rows are skipped once each.");
            var forced = new CombinationRecord { wasPresent = true, decision = CombinationDecision.Pending, recommendedEnabled = false };
            result = DemoPipeline.ConfirmPendingSnapshot(new[] { forced }, PendingAction.EnableAll);
            Assert.That(forced.decision, Is.EqualTo(CombinationDecision.Enabled)); Assert.That(result.enabled, Is.EqualTo(1));
            var disabled = new CombinationRecord { wasPresent = true, decision = CombinationDecision.Pending, recommendedEnabled = true };
            result = DemoPipeline.ConfirmPendingSnapshot(new[] { disabled }, PendingAction.DisableAll);
            Assert.That(disabled.decision, Is.EqualTo(CombinationDecision.Disabled)); Assert.That(result.disabled, Is.EqualTo(1));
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
            DemoPipeline.Queue(settings, c, false);
            Assert.That(windows.upload, Is.EqualTo(OperationStatus.Uploaded));
        }

        [Test]
        public void BlueprintIdsAreUniqueForCanonicalCombinationsWithSharedPrefixes()
        {
            CombinationEngine.Reconcile(settings);
            foreach (var record in settings.combinations) record.blueprintId = "DEMO-truncated-collision";
            CombinationEngine.Reconcile(settings);
            var ids = settings.combinations.Select(x => x.blueprintId).ToArray();
            Assert.That(ids.Distinct().Count(), Is.EqualTo(ids.Length));
            Assert.That(ids.All(x => x.StartsWith("DEMO-BP-")), Is.True);
        }

        [Test]
        public void ExplicitLatestSelectionReuploadsButRetryNeverRepeatsSuccess()
        {
            CombinationEngine.Reconcile(settings);
            var c = settings.combinations.First(); c.decision = CombinationDecision.Enabled;
            var latest = settings.FindPlatform(c.id, UploadPlatform.Windows);
            latest.upload = OperationStatus.Uploaded; latest.build = OperationStatus.Built;
            latest.freshness = DemoFreshness.Latest; latest.selected = true; latest.attemptId = "windows-success";
            var priorSuccess = settings.FindPlatform(c.id, UploadPlatform.Android);
            priorSuccess.build = OperationStatus.Built; priorSuccess.upload = OperationStatus.Uploaded;
            priorSuccess.freshness = DemoFreshness.Latest; priorSuccess.selected = true; priorSuccess.attemptId = "android-success";
            var neverRun = settings.FindPlatform(c.id, UploadPlatform.IOS);
            neverRun.selected = true; neverRun.attemptId = "";

            DemoPipeline.Queue(settings, c, false, true);
            Assert.That(latest.upload, Is.EqualTo(OperationStatus.Uploaded));
            Assert.That(priorSuccess.upload, Is.EqualTo(OperationStatus.Uploaded));
            Assert.That(neverRun.build, Is.EqualTo(OperationStatus.NotStarted));
            priorSuccess.selected = false;
            DemoPipeline.Queue(settings, c, true);
            Assert.That(latest.build, Is.EqualTo(OperationStatus.Queued));
            Assert.That(latest.upload, Is.EqualTo(OperationStatus.NotStarted));
            Assert.That(priorSuccess.upload, Is.EqualTo(OperationStatus.Uploaded));
            Assert.That(DemoPipeline.Freshness(priorSuccess), Is.EqualTo(DemoFreshness.Latest));
        }

        [Test]
        public void NonLatestBulkSelectionDoesNotSelectLatestAndWarningCountsOnlyNewTargets()
        {
            var latest = new PlatformRecord { upload = OperationStatus.Uploaded, freshness = DemoFreshness.Latest };
            var alreadySelectedLatest = new PlatformRecord { upload = OperationStatus.Uploaded, selected = true, freshness = DemoFreshness.Latest };
            var fresh = new PlatformRecord { freshness = DemoFreshness.New };
            var unknown = new PlatformRecord { freshness = DemoFreshness.Unknown };
            var states = new[] { latest, alreadySelectedLatest, fresh, unknown };
            Assert.That(DemoPipeline.CountNewLatestSelections(states), Is.EqualTo(1));
            DemoPipeline.SetSelections(states, true, true);
            Assert.That(latest.selected, Is.False);
            Assert.That(alreadySelectedLatest.selected, Is.False);
            Assert.That(fresh.selected, Is.True);
            Assert.That(unknown.selected, Is.True);
            DemoPipeline.SetSelections(states, false, false);
            Assert.That(states.Any(x => x.selected), Is.False);
        }

        [Test]
        public void ConfigurationChangeMarksLatestAsChangedWithoutOverwritingManualSelection()
        {
            CombinationEngine.Reconcile(settings);
            var platformRecords = settings.platforms.Take(3).ToArray();
            platformRecords[0].upload = OperationStatus.Uploaded; platformRecords[0].freshness = DemoFreshness.Latest;
            platformRecords[0].selected = false; platformRecords[0].selectionOverridden = false;
            platformRecords[1].upload = OperationStatus.Uploaded; platformRecords[1].freshness = DemoFreshness.Latest;
            platformRecords[1].selected = false; platformRecords[1].selectionOverridden = true;
            platformRecords[2].upload = OperationStatus.Uploaded; platformRecords[2].freshness = DemoFreshness.Unknown;
            platformRecords[2].selected = false; platformRecords[2].selectionOverridden = false;
            DemoPipeline.MarkConfigurationChanged(settings);
            Assert.That(platformRecords[0].upload, Is.EqualTo(OperationStatus.Uploaded));
            Assert.That(platformRecords[0].freshness, Is.EqualTo(DemoFreshness.Changed));
            Assert.That(platformRecords[0].selected, Is.True);
            Assert.That(platformRecords[1].freshness, Is.EqualTo(DemoFreshness.Changed));
            Assert.That(platformRecords[1].selected, Is.False);
            Assert.That(platformRecords[2].freshness, Is.EqualTo(DemoFreshness.Unknown));
            Assert.That(platformRecords[2].selected, Is.True);
        }

        [TestCase(false)]
        [TestCase(true)]
        public void PreviewUtilityCloneStaysIsolatedAndPreservesCleanOrDirtySource(bool dirty)
        {
            var activeBefore = SceneManager.GetActiveScene();
            string sourceSceneAsset = null;
            var sourceScene = OpenTestScene("PreviewCloneSource", out sourceSceneAsset);
            GameObject source = null, clone = null;
            try
            {
                SceneManager.SetActiveScene(sourceScene);
                source = new GameObject("Source"); SceneManager.MoveGameObjectToScene(source, sourceScene);
                var duplicateA = new GameObject("Duplicate"); duplicateA.transform.SetParent(source.transform, false);
                var duplicateB = new GameObject("Duplicate"); duplicateB.transform.SetParent(source.transform, false);
                duplicateB.SetActive(false);
                source.AddComponent<PreviewCloneLifecycleProbe>();
                if (dirty) EditorSceneManager.MarkSceneDirty(sourceScene);
                else
                {
                    Assert.That(EditorSceneManager.SaveScene(sourceScene, sourceSceneAsset), Is.True,
                        "Could not save the test-owned scene asset used to establish a clean scene.");
                }
                bool wasDirty = sourceScene.isDirty; int rootCount = sourceScene.rootCount;
                Assert.That(wasDirty, Is.EqualTo(dirty), "The test setup must produce the requested source Scene dirty state.");

                var previewUtility = new PreviewRenderUtility();
                var expectedPreviewScene = previewUtility.camera.scene;
                try
                {
                    int sceneCountBeforeClone = SceneManager.sceneCount;
                    PreviewCloneLifecycleProbe.Arm(source, expectedPreviewScene, wasDirty, rootCount);
                    clone = PreviewCloneUtility.CloneIntoPreviewUtility(source, previewUtility);
                    Assert.That(clone, Is.Not.Null);
                    Assert.That(clone.scene, Is.EqualTo(expectedPreviewScene),
                        "The clone must be instantiated directly into PreviewRenderUtility's camera Scene.");
                    var clonedProbe = clone.GetComponent<PreviewCloneLifecycleProbe>();
                    Assert.That(clonedProbe, Is.Not.Null,
                        "Unity must copy the test probe component with the direct preview clone.");
                    Assert.That(clonedProbe.enabled, Is.False,
                        "The preview helper must suppress cloned behaviours immediately after instantiation.");
                    AssertProbeCallbacksIfObserved();
                    Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(sourceScene));
                    Assert.That(SceneManager.sceneCount, Is.EqualTo(sceneCountBeforeClone),
                        "Preview cloning must not open or close any regular Scene.");
                    Assert.That(PreviewCloneUtility.MapBySiblingIndices(source.transform, clone.transform, duplicateB.transform).gameObject.activeSelf, Is.False);
                    Assert.That(sourceScene.rootCount, Is.EqualTo(rootCount));
                    Assert.That(source.activeSelf, Is.True);
                    Assert.That(duplicateB.activeSelf, Is.False);
                    Assert.That(sourceScene.isDirty, Is.EqualTo(wasDirty));
                }
                finally
                {
                    PreviewCloneLifecycleProbe.Disarm();
                    if (clone != null) Object.DestroyImmediate(clone);
                    previewUtility.Cleanup();
                }
                Assert.That(expectedPreviewScene.IsValid(), Is.False,
                    "PreviewRenderUtility cleanup must close its private Preview Scene.");
                Assert.That(clone == null, Is.True,
                    "PreviewRenderUtility cleanup must destroy directly instantiated preview roots.");
            }
            finally
            {
                if (activeBefore.IsValid()) SceneManager.SetActiveScene(activeBefore);
                if (sourceScene.IsValid()) EditorSceneManager.CloseScene(sourceScene, true);
                if (!string.IsNullOrEmpty(sourceSceneAsset)) AssetDatabase.DeleteAsset(sourceSceneAsset);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void StageUtilityPlacesCloneInPreviewStageAndPreservesSource(bool dirty)
        {
            var openSceneViews = Resources.FindObjectsOfTypeAll<SceneView>();
            bool createdSceneView = openSceneViews.Length == 0;
            var sceneView = createdSceneView ? EditorWindow.GetWindow<SceneView>() : openSceneViews[0];
            Assert.That(sceneView, Is.Not.Null, "The stage navigation test requires a Scene view.");
            sceneView.Focus();
            var priorStage = StageUtility.GetCurrentStage();
            var activeBefore = SceneManager.GetActiveScene();
            string sourceSceneAsset = null;
            var sourceScene = OpenTestScene("NativePreviewStageSource", out sourceSceneAsset);
            GameObject source = null;
            CombinationPreviewStage stage = null;
            try
            {
                Assert.That(SceneManager.SetActiveScene(sourceScene), Is.True);
                source = new GameObject("Preview stage test source");
                source.AddComponent<PreviewCloneLifecycleProbe>();
                if (dirty) EditorSceneManager.MarkSceneDirty(sourceScene);
                else Assert.That(EditorSceneManager.SaveScene(sourceScene, sourceSceneAsset), Is.True,
                    "Could not establish a clean source Scene for the preview-stage test.");
                bool sourceWasDirty = sourceScene.isDirty;
                int sourceRootCount = sourceScene.rootCount;
                Assert.That(sourceWasDirty, Is.EqualTo(dirty));
                stage = ScriptableObject.CreateInstance<CombinationPreviewStage>();
                Assert.That(stage == null, Is.False, "Unity must create the custom preview Stage instance.");
                stage.Initialize(source, settings, new string[0], "Test");
                StageUtility.GoToStage(stage, false);
                Assert.That(stage == null, Is.False,
                    "StageUtility.GoToStage must not invalidate the supplied Stage instance.");
                Assert.That(stage.stageHandle.IsValid(), Is.True,
                    "The custom Stage must have a valid handle after navigation.");
                Assert.That(StageUtility.GetCurrentStage(), Is.SameAs(stage));
                Assert.That(stage.PreviewScene.IsValid(), Is.True,
                    "The opened PreviewSceneStage must expose its destination Scene.");
                Assert.That(EditorSceneManager.IsPreviewScene(stage.PreviewScene), Is.True,
                    "The stage destination must be a Unity Preview Scene.");
                Assert.That(stage.PreviewRoot, Is.Null,
                    "Preview content is created only after Unity completes stage navigation.");
                int sceneCountBeforeClone = SceneManager.sceneCount;
                PreviewCloneLifecycleProbe.Arm(source, stage.PreviewScene, sourceWasDirty, sourceRootCount);
                stage.CreatePreviewContent();
                Assert.That(stage.PreviewRoot, Is.Not.Null,
                    "Creating preview content after stage navigation must clone the source into the stage.");
                Assert.That(stage.PreviewRoot.scene, Is.EqualTo(stage.PreviewScene),
                    "The clone must be instantiated directly into the exact Preview Scene controlled by the stage.");
                var clonedProbe = stage.PreviewRoot.GetComponent<PreviewCloneLifecycleProbe>();
                Assert.That(clonedProbe, Is.Not.Null,
                    "Unity must copy the test probe component with the direct preview clone.");
                Assert.That(clonedProbe.enabled, Is.False,
                    "The preview helper must suppress cloned behaviours immediately after instantiation.");
                AssertProbeCallbacksIfObserved();
                Assert.That(stage.PreviewScene.IsValid(), Is.True,
                    "Preview cloning must leave the active preview Scene valid.");
                Assert.That(StageUtility.GetStageHandle(stage.PreviewRoot), Is.EqualTo(stage.stageHandle),
                    "The clone must belong to the active PreviewSceneStage.");
                Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(sourceScene),
                    "Preview-stage cloning must leave the source as the active Scene.");
                Assert.That(SceneManager.sceneCount, Is.EqualTo(sceneCountBeforeClone),
                    "Preview cloning must not open or close any regular Scene.");
                Assert.That(sourceScene.rootCount, Is.EqualTo(sourceRootCount));
                Assert.That(sourceScene.isDirty, Is.EqualTo(sourceWasDirty));
                stage.UpdateSelection(new[] { a.id }, "Changed selection");
                if (priorStage != null) StageUtility.GoToStage(priorStage, true);
                else StageUtility.GoToMainStage();
                var expectedStage = priorStage ?? StageUtility.GetMainStage();
                Assert.That(StageUtility.GetCurrentStage().stageHandle, Is.EqualTo(expectedStage.stageHandle),
                    "Preview close must restore the captured stage, or MainStage when the runner reported no current stage.");
                Assert.That(stage.PreviewRoot == null, Is.True,
                    "Closing the preview Stage must destroy its directly instantiated clone.");
                Assert.That(stage.PreviewScene.IsValid(), Is.False,
                    "Closing the preview Stage must dispose its destination Preview Scene.");
            }
            finally
            {
                PreviewCloneLifecycleProbe.Disarm();
                if (StageUtility.GetCurrentStage() == stage)
                {
                    if (priorStage != null) StageUtility.GoToStage(priorStage, true);
                    else StageUtility.GoToMainStage();
                }
                if (stage != null) Object.DestroyImmediate(stage);
                if (source != null) Object.DestroyImmediate(source);
                if (activeBefore.IsValid()) SceneManager.SetActiveScene(activeBefore);
                if (sourceScene.IsValid()) EditorSceneManager.CloseScene(sourceScene, true);
                if (!string.IsNullOrEmpty(sourceSceneAsset)) AssetDatabase.DeleteAsset(sourceSceneAsset);
                if (createdSceneView && sceneView != null) sceneView.Close();
            }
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
            var concurrentSuccess = settings.FindPlatform(c.id, UploadPlatform.Android);
            Assert.That(concurrentSuccess.upload, Is.EqualTo(OperationStatus.Verifying));
            var concurrentAttempt = concurrentSuccess.attemptId;
            var failedAttempt = state.attemptId;
            state.injectUploadFailure = false;
            DemoPipeline.Queue(settings, c);
            Assert.That(concurrentSuccess.upload, Is.EqualTo(OperationStatus.Verifying));
            Assert.That(concurrentSuccess.attemptId, Is.EqualTo(concurrentAttempt));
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
        public void SharedFailurePausesAllActiveTargetsUntilExplicitResume()
        {
            CombinationEngine.Reconcile(settings);
            var c = settings.combinations.First(); c.decision = CombinationDecision.Enabled;
            var windows = settings.FindPlatform(c.id, UploadPlatform.Windows);
            var android = settings.FindPlatform(c.id, UploadPlatform.Android);
            DemoPipeline.Queue(settings, c);
            DemoPipeline.PauseForSharedFailure(settings);
            DemoPipeline.Tick(settings, 3f);
            Assert.That(windows.build, Is.EqualTo(OperationStatus.Queued));
            Assert.That(android.build, Is.EqualTo(OperationStatus.Queued));
            DemoPipeline.ResumeAfterSharedFailure(settings);
            DemoPipeline.Tick(settings, 3f);
            Assert.That(windows.build, Is.EqualTo(OperationStatus.Built));
            Assert.That(android.build, Is.EqualTo(OperationStatus.Built));
        }

        [Test]
        public void IsolatedBuildFailureDoesNotStopOtherPlatformAndDisabledRunIsCanceled()
        {
            CombinationEngine.Reconcile(settings);
            var c = settings.combinations.First(); c.decision = CombinationDecision.Enabled;
            var windows = settings.FindPlatform(c.id, UploadPlatform.Windows);
            var android = settings.FindPlatform(c.id, UploadPlatform.Android);
            windows.injectBuildFailure = true;
            DemoPipeline.Queue(settings, c);
            DemoPipeline.Tick(settings, 3f);
            Assert.That(windows.build, Is.EqualTo(OperationStatus.BuildFailed));
            Assert.That(android.build, Is.EqualTo(OperationStatus.Built));
            c.decision = CombinationDecision.Disabled;
            DemoPipeline.Tick(settings, 1f);
            Assert.That(android.upload, Is.EqualTo(OperationStatus.Canceled));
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
        public void ThumbnailCacheInvalidatesConfigurationAndBoundsPlaceholderResources()
        {
            var cache = new CombinationThumbnailCache();
            var firstCombination = new CombinationRecord { id = "one", optionIds = new List<string> { a.id } };
            string label;
            var first = cache.Get("visible-card", null, settings, firstCombination, out label);
            Assert.That(cache.Count, Is.EqualTo(1));
            Assert.That(label, Is.EqualTo("No preview"));
            Assert.That(cache.Get("visible-card", null, settings, firstCombination, out label), Is.SameAs(first));
            firstCombination.optionIds = new List<string> { b.id };
            cache.Get("visible-card", null, settings, firstCombination, out label);
            Assert.That(cache.Count, Is.EqualTo(2));
            for (int i = 0; i < 60; i++) cache.Get("card-" + i, null, settings, firstCombination, out label);
            Assert.That(cache.Count, Is.LessThanOrEqualTo(48));
            var resident = cache.Get("resident", null, settings, firstCombination, out label);
            cache.Invalidate();
            Assert.That(cache.Count, Is.Zero);
            Assert.That(resident == null, Is.True);
            resident = cache.Get("after-invalidation", null, settings, firstCombination, out label);
            cache.Dispose();
            Assert.That(cache.Count, Is.Zero);
            Assert.That(resident == null, Is.True);
        }

        [Test]
        public void ThumbnailPlaceholdersDistinguishMissingSourceFromActualRenderFailure()
        {
            var cache = new CombinationThumbnailCache();
            var noRenderer = new GameObject("Preview failure fixture");
            try
            {
                var combination = new CombinationRecord { id = "placeholder-state", optionIds = new List<string> { a.id } };
                string label;
                var noSourceTexture = cache.Get("no-source", null, settings, combination, out label);
                Assert.That(noSourceTexture, Is.Not.Null);
                Assert.That(label, Is.EqualTo("No preview"));

                var failedTexture = cache.Get("no-renderer", noRenderer, settings, combination, out label);
                Assert.That(failedTexture, Is.Not.Null);
                Assert.That(label, Is.EqualTo("Preview failed"));
            }
            finally
            {
                cache.Dispose();
                Object.DestroyImmediate(noRenderer);
            }
        }

        [TestCase(false)]
        [TestCase(true)]
        public void RenderedThumbnailRestoresActiveSceneAndPreservesCleanAndDirtySource(bool dirty)
        {
            var activeBefore = SceneManager.GetActiveScene();
            string sourceSceneAsset = null;
            var sourceScene = OpenTestScene("ThumbnailSource", out sourceSceneAsset);
            GameObject source = null;
            var cache = new CombinationThumbnailCache();
            try
            {
                SceneManager.SetActiveScene(sourceScene);
                source = GameObject.CreatePrimitive(PrimitiveType.Cube);
                source.name = "Thumbnail source";
                source.AddComponent<PreviewCloneLifecycleProbe>();
                if (dirty) EditorSceneManager.MarkSceneDirty(sourceScene);
                else
                {
                    Assert.That(EditorSceneManager.SaveScene(sourceScene, sourceSceneAsset), Is.True,
                        "Could not save the test-owned scene asset used to establish a clean scene.");
                }
                bool wasDirty = sourceScene.isDirty;
                int rootCount = sourceScene.rootCount;
                Assert.That(wasDirty, Is.EqualTo(dirty), "The test setup must produce the requested source Scene dirty state.");
                var combination = new CombinationRecord { id = "thumbnail-source", optionIds = new List<string>() };

                string label;
                int sceneCountBeforeThumbnail = SceneManager.sceneCount;
                cache.Get("thumbnail-source", source, settings, combination, out label);

                Assert.That(label.StartsWith("Rendered preview", StringComparison.Ordinal), Is.True,
                    "The fixture cube must exercise the isolated camera render path, not the fallback placeholder.");
                Assert.That(SceneManager.GetActiveScene(), Is.EqualTo(sourceScene));
                Assert.That(SceneManager.sceneCount, Is.EqualTo(sceneCountBeforeThumbnail),
                    "Thumbnail rendering must not open or close any regular Scene.");
                Assert.That(sourceScene.rootCount, Is.EqualTo(rootCount));
                Assert.That(sourceScene.isDirty, Is.EqualTo(wasDirty));
                Assert.That(source != null, Is.True);
            }
            finally
            {
                cache.Dispose();
                if (source != null) Object.DestroyImmediate(source);
                if (activeBefore.IsValid()) SceneManager.SetActiveScene(activeBefore);
                if (sourceScene.IsValid()) EditorSceneManager.CloseScene(sourceScene, true);
                if (!string.IsNullOrEmpty(sourceSceneAsset)) AssetDatabase.DeleteAsset(sourceSceneAsset);
            }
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
