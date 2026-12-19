# Avatar Preset Uploader

An interactive Unity Editor prototype for configuring avatar feature combinations, reviewing isolated previews, and exploring a simulated multi-platform build and publish flow.

- Package: `io.github.udon-works.avatar-preset-uploader`
- Unity target: **2022.3.22f1**
- License: MIT

## Install in an isolated project

1. Create a disposable Unity **2022.3.22f1** project. Do not use a personal avatar project or Varg.
2. Add this repository as a local package. For a copy at `Packages/AvatarPresetUploader`, add `"io.github.udon-works.avatar-preset-uploader": "file:AvatarPresetUploader"` to `Packages/manifest.json`.
3. Open **Tools > Udon Works > Avatar Preset Uploader**. The first launch creates project settings with sample groups and combinations.
4. Navigate the numbered tabs freely. Configure one source avatar or prefab, feature groups/options and target references, then apply changes to regenerate combinations.

Choose One groups generate zero or one option. Multiple Allowed groups generate all subsets, including the empty subset. Exclusion rules remove invalid combinations. Stable option IDs form canonical combination identities; display names and group ordering do not affect identity. Disappeared combinations keep their historical display name, demo Blueprint ID, decision history and per-platform state. Reappearing combinations become Pending and recommend the last confirmed decision.

## Combinations

The left filters combine with AND and include collapsible option filters, decision/history, upload freshness/execution failure and name search. The visible card grid renders thumbnails on demand in isolated Preview Scenes and prioritizes cards in the visible scroll rows. The LRU cache holds at most 48 textures and is invalidated by Configure edits; rendered images say **Rendered preview · DEMO**. If there is no source or rendering fails, the card shows a labeled placeholder. Selecting a card changes its details and any open Scene preview independently of its enabled state. Name overrides are edited in the selected-card detail.

The native Scene view preview uses Unity's `PreviewSceneStage`. Stage opening creates its preview Scene first; after Unity finishes navigation, the avatar clone is instantiated directly into a disposable regular staging Scene with `Object.Instantiate(source, stagingScene)`, then moved into the stage's exact preview Scene with `SceneManager.MoveGameObjectToScene`. Thumbnails use `PreviewRenderUtility.AddSingleGO` to move their clones into its private Preview Scene. The staging Scene is copied from the package's empty fixture to a unique temporary asset under `Assets` and opened additively without changing the active Scene. Cleanup closes the staging Scene and deletes only its temporary asset. This keeps transient objects out of existing source Scenes and avoids intentionally changing their hierarchy or dirty state, including when the Editor has an untitled scene. Registered target state is applied by sibling-index correspondence, so duplicate object names are safe. Closing the preview returns to the stage that was open before it; leaving through Unity navigation does not force navigation back. Scene tests verify clean and dirty source states, active Scene preservation, and staging Scene/asset cleanup. Unity invokes clone lifecycle callbacks during instantiation before the prototype can disable non-rendering behaviours and colliders or stop particles; scripts with `Awake` or `OnEnable` external side effects may therefore still cause effects outside the clone. Arbitrary avatar scripts are not guaranteed side-effect-free and require isolated host review.

Pending decisions remain unconfirmed until chosen. The pending-only bulk menu supports recommendation/opposite recommendation/enable all/disable all and filtered/all scope. Enabled-state bulk controls are separate from publish selection and state their scope.

## Build & Publish

Only confirmed Enabled combinations are eligible; Pending rows remain excluded and are counted in the fixed header. Windows, Android and iOS are independently selectable per combination with row, column and whole-table controls. The fixed header/footer surround a virtualized scrolling matrix. Freshness (New/Update/Latest/Unknown) is displayed separately from operation status. Source, target, group-mode, option-membership or exclusion changes mark known Latest records Update and select them by default unless a manual selection override exists. Selecting newly selected Latest targets shows one aggregate modal with cancel, select non-latest only, or select all. Reset selection follows the demo freshness recommendation and clears manual overrides.

All execution is local simulation. The UI displays operation progress and retains an operation-key snapshot across editor restart. Build/upload failures are per target and unrelated targets continue. The shared-failure demo injection pauses all work until resumed. Cancellation leaves successful operations intact. A normal new run explicitly selecting a Latest target starts a new simulated build/upload attempt; the error-panel retry path excludes Uploaded operations and reuses a successful Built stage. This is deterministic demo state, not SDK behavior or remote freshness verification.

Failure cells open an adjacent error detail panel with combination/platform, failed stage, error text, related source target when identifiable, raw log, copy and previous/next failure navigation. Obsolete upload management lists successful demo records for disabled or disappeared combinations; explicit deletion with confirmation removes only the local simulated record.

## EditMode tests

The focused suite is in `Tests/Editor/PresetValidatorTests.cs`. It covers empty/one/multiple combination generation, exclusions, canonical identity, name history, reappearance recommendations, unique Blueprint IDs, pending-only actions, platform selection, latest reupload versus retry, build/upload failure, cancellation, shared-failure pause/resume, restart state, direct Preview Scene clone isolation for clean and dirty source scenes, duplicate object names, thumbnail cache invalidation/bounds, disposal and serialization.

Run the suite in a disposable **Unity 2022.3.22f1** project with Unity Test Framework installed. Add this package locally, then open **Window > General > Test Runner > EditMode** and run the package tests. Tests create their own temporary settings, textures and scenes. They do not contact SDK services or modify Varg.

## Host UI and scene verification still required

Unity is unavailable in the implementation VM, so the following checks and screenshots have **not been run**. Run them in the isolated project and keep screenshots of the Combinations and Build & Publish tabs at approximately **1200×800** and the minimum supported **620×440** window size.

1. Configure no groups, one Choose One option, and two Multiple Allowed options; verify 1, 2 and 4 combinations, then add an exclusion and verify the excluded rows disappear.
2. Rename an option and reorder its group; confirm canonical IDs persist. Confirm a combination, remove and restore its option record, and verify it returns Pending with the prior recommendation, historical name and Blueprint ID. Also remove an option with a multi-option historical display name and verify the full name is retained.
3. Scroll the grid and confirm only visible cards render. Change source, target references and group configuration; verify thumbnails refresh. Exercise option filters, pending/history, freshness/failure and name search, reset, every pending bulk action, filtered/all scopes, and enabled-state controls.
4. Assign a disposable source avatar. Test an original scene that is clean and another already dirty. Record hierarchy, active states, scene dirty flag, active Scene, active stage and Undo state; open the Scene preview, orbit/pan/zoom, select another card while it remains open, then close. Confirm the prior active Scene, stage and source scene state are preserved. Repeat by navigating to another stage while the preview is open and by closing the tool window. Check thumbnail texture cleanup and confirm thumbnail rendering also restores the active Scene.
5. Select and run one platform, then another. Exercise individual/row/column/table selection and mixed tri-state controls. Test latest warning cancel, non-latest-only and select-all, including newly selected counts. Verify Pending combinations never appear in or enter execution.
6. Inject a build failure, upload failure and shared pipeline pause. Inspect error details and related target selection, retry, cancel, resume, and close/reopen the window during execution. Confirm retry does not repeat success; normal explicit Latest selection does start a new attempt; restart resumes only unfinished work.
7. After a simulated upload, disable or remove the combination. Cancel an obsolete-record deletion once, then explicitly delete a mock record and verify only that local record disappears.

## Prototype boundaries

- There are no VRChat SDK, authentication, network, real build/upload, remote version check/reconciliation or remote deletion calls. All statuses and Blueprint IDs are clearly demo state.
- Clone `Awake`/`OnEnable` callbacks can run before behaviours are disabled. Temporary clone roots are created in a dedicated staging Scene before they move to the Preview Scene; arbitrary source scripts could still produce external side effects. The prototype cannot guarantee isolation from such scripts.
- Thumbnail framing assumes a conventional avatar facing +Z. Custom camera framing, materials/shaders and unusual renderer setups need Unity host review; no-source or failed renders use a labeled placeholder.
- No fingerprints, valid artifact reuse/retention, remote reconciliation, real SDK concurrency or metadata-only update classification are implemented. Unknown remote state is not inferred from local records.
- Multiple Allowed group generation is exponential. Large-set UI and rendering performance have not been profiled.

No release, VPM listing update or real SDK integration is part of this prototype milestone.
