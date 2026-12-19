# Avatar Preset Uploader

A Unity Editor prototype for configuring avatar feature presets and exploring a simulated multi-preset publish flow. Package: `io.github.udon-works.avatar-preset-uploader`; publisher: Udon Works; license: MIT.

## Install and try

1. Create a Unity **2022.3.22f1** project. A VRChat SDK is not required for this prototype.
2. Add this package to the project as a local UPM/VPM package. For a project-local copy at `Packages/AvatarPresetUploader`, add `"io.github.udon-works.avatar-preset-uploader": "file:AvatarPresetUploader"` to `Packages/manifest.json`. Adjust the relative path if the package folder is elsewhere. A VCC/ALCOM local package source can also be used.
3. Open **Tools > Udon Works > Avatar Preset Uploader**. The first launch creates `Assets/AvatarPresetUploader/AvatarPresetUploaderSettings.asset` with generic sample groups and a preset.
4. In **Configure**, choose an avatar root, configure groups/options, assign inclusion targets, and add mutual-exclusion rules. In **Presets**, create or edit presets and select options. **Preview** shows computed inclusion and constraint errors. **Publish (DEMO)** lets you select multiple presets, choose PC or Android, and queue the simulated workflow.
5. Close and reopen the window to confirm settings are retained. Save the scene before assigning scene objects so Unity GlobalObjectIds can resolve after reopening. Use Unity Undo/Redo for settings edits.

The repository itself is a package, not a Unity project. To run EditMode tests, use a Unity 2022.3 project with Unity Test Framework installed, add the package, then run **Window > General > Test Runner > EditMode** and select the package tests.

## Prototype boundaries

- Preview is a labeled selection simulation. It does not clone, activate, build, or mutate a scene object, prefab, asset, or avatar.
- The Expressions Menu panel is representative demo content. VRChat SDK discovery and menu integration are not implemented.
- Queue entries, validation/build/upload statuses, and generated Blueprint IDs are all marked **DEMO** and exist only in the local settings asset. There is no SDK validation, build invocation, authentication, or network upload.
- Group and option targets are stored as Unity GlobalObjectId strings. The settings asset is project-owned; assign persistent prefab or saved scene objects in the project where the settings are used.
- VRChat SDK, NDMF, Modular Avatar, and VRC Outfit Batch Uploader are not dependencies. No third-party implementation code is bundled.

## Tests

EditMode tests cover choose-one cardinality, multi-select behavior, exclusion rules involving always-included options, preset-name validation, and Unity serialization round-tripping of settings data. The test assembly is guarded by `UNITY_INCLUDE_TESTS` and requires Unity Test Framework in the host test project.

## Future integration boundaries

Avatar Variant Selector demonstrates a VPM-distributed, dependency-light way to manage avatar variants and Blueprint IDs. VRC Outfit Batch Uploader shows the practical coupling that real upload automation has to the VRChat SDK and platform switching; its MIT license would require an attribution notice if code were reused. This prototype reuses neither project's code.

If a later milestone adds non-destructive avatar transformations, evaluate NDMF's build/preview lifecycle and Modular Avatar's editor patterns. Keep SDK and NDMF integration optional until a specific real build behavior is approved and verified. This UI milestone deliberately stops before that boundary.

- [Avatar Variant Selector](https://github.com/minminmean/AvatarVariantSelector)
- [VRC Outfit Batch Uploader](https://github.com/TheSilentD3ath/VRChat-outfit-batch-uploader)
- [NDMF](https://github.com/bdunderscore/ndmf)
- [Modular Avatar documentation](https://modular-avatar.nadena.dev/docs)
- [Unity 2022.3 EditorWindow reference](https://docs.unity3d.com/2022.3/Documentation/ScriptReference/EditorWindow.html)