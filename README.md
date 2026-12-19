# Avatar Preset Uploader

A Unity Editor interaction prototype for the next Avatar Preset Uploader milestone. It generates combinations from configured feature groups, records decisions by stable option identity, previews a selected card in an isolated Scene stage, and presents a simulated multi-platform build and upload workflow.

- Package: `io.github.udon-works.avatar-preset-uploader`
- Unity target: **2022.3.22f1**
- License: MIT

## Install in an isolated project

1. Create a disposable Unity **2022.3.22f1** project. Do not use a personal avatar project or Varg.
2. Add this repository as a local package. For a copy at `Packages/AvatarPresetUploader`, add `"io.github.udon-works.avatar-preset-uploader": "file:AvatarPresetUploader"` to `Packages/manifest.json`.
3. Open **Tools > Udon Works > Avatar Preset Uploader**. The first launch creates a project settings asset with sample groups and automatically generated combinations.
4. Use the numbered tabs freely. Configure a source avatar or prefab, feature groups/options and target references, then apply changes to regenerate combinations.

Choose One groups generate zero or one selected option. Multiple Allowed groups generate every subset, including the empty subset. Exclusion rules remove invalid combinations. Option IDs form the canonical combination key; names and group order do not. Disappeared combination records, name overrides, demo Blueprint IDs and platform history remain in project settings. A reappearing combination returns as Pending with its previous confirmed decision as the recommendation.

In **Combinations**, the left filters combine with AND. Cards are generated on demand as deterministic demo thumbnails and cached until the window closes. Selecting a card changes its detail independently of its enabled state. Confirm Pending decisions on the card or use the pending-only bulk menu; the menu offers filtered and all-pending scopes. Enabled-state bulk actions also state their filtered or all scope.

In **Build & Publish**, only confirmed Enabled combinations appear. Windows, Android and iOS selections are independent. Use row, column and whole-table controls; selecting a target marked Uploaded opens one aggregate warning for that action. The fixed header and footer remain in place while visible table rows are drawn. **Demo failure** can inject a one-shot build or upload failure. Failed cells open details; retries keep successful stages and resume unfinished work. The local operation records persist in the settings asset. **Obsolete uploads** lists successful demo records for disabled or disappeared combinations; deletion requires confirmation and removes only the local simulated record.

## EditMode tests

The focused suite is in `Tests/Editor/PresetValidatorTests.cs`. It covers empty/one/multiple combination generation, exclusions, canonical identity under rename/reorder, reappearance recommendations and obsolete history, pending-only scoped actions, independent platforms, build/upload failure and retry, cancellation, restart recovery, serialization, and thumbnail cache disposal.

To run it, use an isolated Unity 2022.3.22f1 project with Unity Test Framework installed, add this package locally, then open **Window > General > Test Runner > EditMode** and run the package tests. The tests use transient settings and textures; they do not create a source avatar project, contact SDK services, or modify Varg.

## Host UI and scene verification

The implementation environment did not contain Unity, so the following Unity runtime checks remain unverified. Run them in the isolated project above and retain screenshots of the Combinations and Build & Publish tabs at approximately **1200×800** and the minimum supported **620×440** window size.

1. In Configure, test an empty setup, one Choose One group, and a Multiple Allowed group with two options. Apply and confirm the resulting counts (1, 2, and 4 before exclusions); add an exclusion and verify its combinations disappear.
2. Rename an option and move its group up/down. Confirm the canonical IDs remain the same. Confirm one combination Enabled, remove one of its options, apply, restore that option with the same option record, and apply again. Confirm it returns Pending with its previous recommendation and keeps its demo Blueprint ID/history.
3. In Combinations, exercise each option's Any/Include/Exclude filter with more than one active condition, name search, pending, enabled/disabled and upload filters, reset, recommendation/opposite/enable-all/disable-all actions, filtered versus all scopes, and bulk enabled-state actions. Verify confirmed cards do not change under pending-only actions.
4. Assign a disposable source avatar in the isolated project. Capture a clean scene's hierarchy, object active states, scene dirty flag and Undo state. Open the isolated Scene preview, orbit/pan/zoom, close it, and verify the prior stage and captured source state are unchanged. Repeat with a scene that was already dirty; verify it remains dirty and its edits remain. Close the editor window while preview is open and verify stage restoration. Confirm thumbnail textures are disposed when the window closes.
5. Enable a combination and run one platform, then run another platform for the same combination. Verify independent selections and statuses. Exercise row, column and whole-table select/clear, including mixed states. Manually select an Uploaded target and verify the warning's cancel, non-latest-only and select-all choices. Confirm Pending combinations never enter the table.
6. Inject and inspect a build failure, retry; inject and inspect an upload failure, retry; cancel an active simulation; close/reopen the window during an active operation. Confirm success is not repeated and only unfinished work resumes. Check verifying, queued, building, built, uploading, uploaded, canceled and both failure states.
7. After a successful demo upload, disable or remove that combination and regenerate. Open obsolete-upload management, cancel a deletion once, then explicitly delete a mock record and confirm only its local record is removed.

## Prototype boundaries and unresolved limitations

- Every build, upload, failure, Blueprint ID and deletion shown by this prototype is deterministic local demo state. No VRChat SDK, authentication, network call, real remote reconciliation or real deletion is implemented.
- Thumbnails are generated demo swatches, not rendered avatar variants. The card grid exercises visible-card lazy creation, cache reuse and disposal; it does not establish avatar thumbnail rendering performance.
- The Scene preview clones the assigned source into Unity's PreviewSceneStage and applies registered target active states to that clone. Compatibility with every source type, prefab stage, NDMF, Modular Avatar, custom editor scripts and Unity editor lifecycle has not been verified. Run the host scene checks before relying on this preview behavior.
- Fingerprints, change detection, artifact reuse/retention, real concurrent build/upload scheduling and uncertain remote outcome reconciliation require a later approved SDK integration. Unknown real remote state is not represented as latest in this prototype.
- The generated combination set can grow exponentially with Multiple Allowed options. This prototype does not include size/rank filtering or a large-set stress-tested cache budget.

No package release, VPM listing update or real SDK integration is part of this prototype milestone.
