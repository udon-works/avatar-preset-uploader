# Technical design and verification boundaries

This document records candidate implementation approaches, not verified SDK capabilities. The [product specification](specification.md) defines the agreed target behavior.

## Preview and generation

Evaluate Unity EditorSceneManager.NewPreviewScene and PreviewSceneStage for isolated Scene view preview. Validate stage restoration, disposal, source object and asset immutability, Undo isolation, and preservation of both clean and already-dirty original scenes. Do not clone into the original scene and delete afterward as a substitute for isolation. Verify compatibility with NDMF and Modular Avatar before real integration. Thumbnail generation should be lazy, cached and prioritize visible cards. Determine the name-override editing location during UI review.

## Identity and change detection

Use stable identifiers and canonical combination keys independent of names. Persist historical decisions, name overrides and Blueprint IDs for disappeared combinations. Investigate per-combination/per-platform fingerprints covering included assets, indirect dependencies, common source data, build settings and transformation inputs. Changes to excluded features should not invalidate unaffected combinations where this can be proven. UI-only changes must not invalidate avatar content. Unknown change status must not be represented as latest. Distinguish metadata-only updates if supported by official SDK APIs. External changes and uncertain upload outcomes require reconciliation; local fingerprints alone are not proof of remote state.

## Execution

Keep independent build and upload state and durable attempt records. Investigate safe pipelining (one build overlapping one upload), platform batching and other concurrency only within verified Unity main-thread, SDK, shared state and service constraints. Verify official platform support and SDK APIs for builds, artifact reuse, upload, metadata updates, deletion, progress, cancellation and remote reconciliation. Do not assume parallel SDK calls are safe. Use a bounded local artifact cache outside source control (candidate: Unity Library); invalidate on relevant input/toolchain changes. Persist identity/history separately. Never blindly retry an uncertain new-avatar creation. Preserve diagnostics across retries; distinguish shared failures from isolated failures.

## Prototype acceptance

The next prototype must support real interaction with the three tabs, automatic combinations and constraints, filters, recommendations and all four pending bulk actions, independent upload selection including row/column/all controls and latest warnings, scrolling, live simulated build/upload progress, failure details and retry of only unfinished operations, and simulated management of obsolete uploads. No real network operations or SDK build/upload/delete calls. Test stable identity, disappearing/reappearing combinations, pending exclusion, bulk scopes, warning choices, per-platform selection, retry and recovery state, and scene isolation. Review actual Unity UI at relevant window sizes. Use an isolated test project, not a personal avatar project. No release or VPM listing update until UI approval.

## Current prototype implementation

The interactive prototype generates combinations from registered options and exclusions, retains canonical combination history and per-combination demo Blueprint IDs, and provides the three freely navigable tabs. Preview roots are cloned directly into the `PreviewSceneStage` scene. The clone helper temporarily makes the destination Scene active, uses the Unity 2022.3 `Object.Instantiate` API, verifies the clone's Scene, and restores the prior active Scene in `finally`; target mapping uses sibling indices. Thumbnail rendering creates an isolated Preview Scene, captures a camera render lazily for visible cards, restores the prior active Scene on every exit path, and disposes old textures through a 48-entry LRU cache. Per-platform freshness and build/upload execution statuses are separate persisted fields. New runs may reupload a manually selected Latest target; the error retry path skips Uploaded targets. A simulated shared pipeline failure pauses all active work.

The Unity Editor EditMode suite and UI have not been run in the implementation environment because Unity is unavailable. Source scene cleanliness, native stage restoration, rendered thumbnail lifecycle, and screenshots at normal/reduced window widths remain host verification requirements in the README. Unity invokes clone lifecycle callbacks during instantiation before the prototype disables behaviours, so arbitrary `Awake`/`OnEnable` side effects are not guaranteed contained. Thumbnail framing assumes an avatar facing +Z. No VRChat SDK/NDMF integration, real change detection, artifact reuse/retention, network reconciliation, remote management, or verified SDK concurrency is present.
