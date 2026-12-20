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
- Keep the existing two-column layout: filters on the left and the combination lists on the right.
- Show a thumbnail grid with lazy generation, visible-card priority and caching. Clicking a card changes the detail preview independently of its enabled state.
- Use the native Scene view for interactive orbit, pan and zoom of a temporary non-destructive preview. Never dirty the original scene, alter source objects/assets, or pollute Undo; restore the previous stage on exit. Preserve existing dirty state.
- The right-hand list starts with a collapsible Pending Review section whenever unresolved combinations exist. It is a prominent secondary presentation of Pending combinations from the same Combinations result set, not a separate list with its own filters. The single Combinations filter pane on the left applies consistently to both Pending Review and the regular list. Pending Review shows only Pending items matching those shared filters; changing filters updates both sections. Do not require a separate editor window or page.
- Pending Review initially appears expanded. Remember the user's collapse/expand preference while the section remains populated. If a newly created Pending combination appears, automatically expand the section so the new review work is noticeable. When the Pending count reaches zero, hide the section; if Pending items appear again after reaching zero, show it expanded.
- Pending Review uses the same combination-card capabilities as the regular list: preview, rename, inspect and change the recommendation, and confirm Enable or Disable. Confirmation is available from both Pending Review and the regular list. A confirmed item immediately leaves Pending Review; it remains visible in the regular list according to the Include pending setting and shared filters.
- The regular list has an Include pending toggle. When enabled, pending combinations can appear alongside confirmed combinations if they match the shared Combinations filters; when disabled, pending combinations are omitted from the regular list. This toggle never affects Pending Review.
- The left filter pane has mutually exclusive Search by Name and Filter by Options modes. Only the selected mode is enabled; the other is visibly disabled. Switching modes preserves each mode's previous criteria, and only the active mode affects the regular list.
- Filter by Options uses collapsible group panels. Each option has three states: Include, Ignore and Exclude. Include is shown with a check, Ignore with a neutral horizontal mark, and Exclude with a subdued distinct mark plus a strike-through option name. Include/Exclude conditions are counted in the group header (for example, `2 conditions`); Ignore is not counted.
- Group matching defaults to Match any. Multiple Allowed groups expose Match all only inside collapsed Advanced matching options; Choose One groups use Match any without exposing a matching-mode control. Group results are combined with AND. Within a group, included options use OR for Match any or AND for Match all; every excluded option is ANDed as a negated condition with the include expression. A group with no Include conditions applies only its Exclude conditions; a group with neither Include nor Exclude conditions imposes no constraint.
- Group panels and the overall Filters panel are collapsible and their expanded states are remembered. Groups with many options initially show a short subset (approximately five) with Show all; Show all and group-local search text are temporary and are not remembered. Group-local search is available when the full option list is expanded.
- Each group has an overflow menu item labeled `Reset filters` with tooltip `Reset filters in this group`. It resets only that group's option states to Ignore and does not change the group definition or options. `Reset all` resets all filter criteria.
- Persist filter criteria across editor restarts. Also remember the selected search mode, group matching mode and panel/group expansion states. Do not persist Show all or group-local search text.
- Keep low-frequency filters such as freshness and execution details in a collapsed advanced area. Keep Pending separate from Enabled/Disabled decision filters.
- Enabled means managed as an avatar; Disabled means not managed; Pending means awaiting an explicit decision. Pending displays a recommended Enabled or Disabled value, not a confirmed decision. New combinations recommend Enabled. Reappearing combinations recommend their previous decision but are Pending; unchanged existing combinations retain their confirmed state.
- Pending decisions are made in exactly two ways: confirm one combination at a time using that card's Enable or Disable action, or confirm all currently filtered Pending combinations together. Do not add multi-selection or bulk overrides that bypass each combination's recommendation.
- The bulk action confirms each targeted combination's current recommendation. Its label communicates whether it covers all Pending combinations (`Confirm all recommendations (N)`) or only the current filtered Pending results (`Confirm all filtered recommendations (N)`). The same single Combinations filter pane determines the target set; there is no separate Pending Review filter. Include pending affects only whether Pending cards also appear in the regular list, not the Pending Review set or bulk target set.
- Show a confirmation dialog only for the bulk action. Use a small modal `EditorWindow` with Unity's standard editor styling so it follows the active Editor theme. The title is `Confirm pending recommendations`; show the number of combinations to be confirmed, a Result summary with the resulting Enabled and Disabled totals, and concise explanatory text that only Pending combinations matching the current Combinations filters are affected and existing confirmed decisions will not change. Provide `Cancel` and `Confirm N` actions, where N is the target count. Cancellation makes no changes. Individual Enable or Disable actions on a card confirm that one combination immediately without a dialog.
- Bulk confirmation applies only to the Pending combinations in the current shared-filter result set; it never modifies already confirmed decisions. If a target is no longer Pending when confirmation is applied, skip it rather than changing its confirmed decision. After confirmation, close the dialog, update Pending Review and the regular list immediately, remove confirmed items from Pending Review, update the pending count, and hide the section when no Pending combinations remain. Show a concise result notification such as `12 combinations confirmed (8 Enabled, 4 Disabled)`; when items were skipped, include the applied and skipped counts.
- Keep bulk enabled-state controls separate from Pending confirmation and upload selection; they must not silently turn a bulk enabled-state change into a Pending confirmation.
- Size/rank filters are deferred until real measurements exist.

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
