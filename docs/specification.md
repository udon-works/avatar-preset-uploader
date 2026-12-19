# Product specification

## Scope and milestone

Avatar Preset Uploader is a generic Unity Editor tool for VRChat. Its purpose is to generate smaller avatar variants by physically excluding unwanted registered features from generated avatars, without modifying the source avatar, prefab, or scene. Ordinary runtime Expressions Menu toggles are not managed by this tool. Unregistered objects and features retain their source state.

The next milestone is an interactive UI/UX prototype in Unity 2022.3.22f1. Simulated data and operations are acceptable and must be clearly identified. Stop for user feedback before implementing real SDK builds, uploads, deletion, or publishing a package release/VPM listing. The existing first prototype is not the target specification.

## 1. Configure

- Use one source avatar or prefab. Register feature groups, options and their target objects; configure mutual exclusion constraints.
- Group types: Choose One (zero or one option) and Multiple Allowed (zero or more). Remove Always Included; leave common features unregistered instead.
- Generate every valid combination automatically, respecting group cardinality and exclusions. No manual preset creation is required.
- Use stable option/group identifiers rather than display names for combination identity. Generate names automatically and allow overrides. Preserve historical names and Blueprint IDs when combinations disappear.

## 2. Combinations

- Numbered tabs (1. Configure, 2. Combinations, 3. Build & Publish) are freely navigable, not a wizard.
- Show a thumbnail grid with lazy generation, visible-card priority and caching. Clicking a card changes the detail preview independently of its enabled state.
- Use the native Scene view for interactive orbit, pan and zoom of a temporary non-destructive preview. Never dirty the original scene, alter source objects/assets, or pollute Undo; restore the previous stage on exit. Preserve existing dirty state.
- Provide collapsible group filters with per-option Any/Include/Exclude, AND across conditions; enabled/pending status, upload status, new/pending and name search; reset filters. Size/rank filters are deferred until real measurements exist.
- Enabled means managed as an avatar; Disabled means not managed; Pending means awaiting an explicit decision. Pending displays a recommended Enabled or Disabled value, not a confirmed decision. New combinations recommend Enabled. Reappearing combinations recommend their previous decision but are Pending; unchanged existing combinations retain their confirmed state.
- Users explicitly enable or disable pending combinations. Show pending count on the tab and a prominent notice while any remain. Provide a pending-only filter.
- Pending-only bulk confirmation: confirm recommendations, confirm opposite recommendations, enable all, disable all. Use a primary recommended action plus dropdown. Do not modify already confirmed decisions.
- Provide compact bulk enabled-state controls with clear all/filtered scope. Do not conflate enabled state with upload selection.

## 3. Build & Publish

- Only confirmed Enabled combinations are eligible. Pending combinations produce a warning and are excluded, but do not block publishing other eligible combinations.
- Always display Windows, Android and iOS columns. Select upload targets independently per combination/platform; support individual, row, column and whole-table selection/clear. No publish-list filters or target-list copy feature.
- Default selection: unpublished, changed, or change status unknown; latest is unselected. Allow manual overrides and reset to recommendations.
- Selecting latest targets requires a modal warning; aggregate bulk warnings once, with cancel, select non-latest only, or select all. Do not warn for deselection.
- Fixed header and footer; scrollable virtualized list for large counts. Display avatar count and platform-operation count. Keep the same table during execution and update states live.
- Distinguish queued, building, built, uploading, uploaded, build failed, upload failed, canceled and verifying. Show overall progress and current operations; show numeric progress only when available. Follow active rows without overriding manual scrolling.
- Track build and upload independently per combination/platform. Continue independent work after isolated failures; pause for shared failures. Retry failed or unfinished operations only; never repeat successful operations unnecessarily. Reuse valid build artifacts where supported. Preserve state across editor restart and reconcile uncertain remote outcomes before retry.
- Error cells open a readable detail panel alongside the list. Include avatar/platform, failed stage, actual error, related object/asset when identifiable, expandable raw log, log copy, retry requirements, previous/next error navigation. Allow selecting related source objects/assets in Unity when possible. No error grouping or root-cause inference feature.
- Manage uploaded avatars in a secondary view: show tool-managed uploads for disabled or disappeared combinations, permit explicit deletion with confirmation only. Never automatically delete remote avatars.
- Use one Blueprint ID per combination across platforms; retain identity/history independently of cached build artifacts.

## Performance and recovery requirements

Automatically parallelize safe work where possible; no user-facing concurrency tuning required. Avoid redundant platform switches, builds and uploads. Distinguish metadata-only changes from avatar content changes where supported. Preserve valid build artifacts locally with bounded retention and explicit cache cleanup; clearing cache must not erase Blueprint IDs or upload history. Record successful upload fingerprints only after confirmed success.

See [technical design](technical-design.md) for implementation candidates and unresolved SDK constraints.
