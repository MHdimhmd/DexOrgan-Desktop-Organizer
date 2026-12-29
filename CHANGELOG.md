# Changelog

## 1.5.5
- Added a persistent Organization Folder selector on the Home screen, defaulting to Desktop.
- File and media organization now scans the selected folder and creates category destinations inside it.
- Added Home-screen Restore Point controls, with manual checkpoints and automatic checkpoints before START ACTION.
- Restore Point tracks file/media and application/game shortcut history and rolls back DexOrgan-recorded operations after the checkpoint.

## 1.5.4
- Rebuilt Minimal system and folder icons as distinct monochrome black-and-white line artwork with no gradients or glass effects. Contrast adapts to light/dark desktop wallpaper.
- Added per-category and per-subcategory ICO+ import for file organization folders.
- Added per-application and per-game custom ICO assignment, persistent across scans; supported .lnk/.url shortcuts receive their custom icon without modifying EXE binaries.
- Added custom icon restore controls and preserved original shortcut icon locations for rollback.

## 1.5.1-media-icons
- Added guaranteed folder-icon fallbacks for every category and subcategory, including blank or missing custom icon values.
- Explicitly applies the configured Media, Photos, and Videos icons, while keeping photos and videos under the shared Folders\\Media destination tree.

## 1.5.1
- Restored original full-colour icons for application and game shortcuts; removed automatic monochrome skinning from the Start Action workflow.
- Added broad photo, video, audio, subtitle, design, 3D, and media-project extension coverage.
- Added a Programming/Libraries destination for DLL and related library/debug files.
- Added installer-package and script/config categories; protected Windows system components remain untouched.
- Added compound archive suffix matching (for example `.tar.gz`).
- Fixed Start Action fallback so only genuinely unknown file types go to Other; disabled or deleted destinations remain respected.
- Fixed extension conflicts such as `.ts` (TypeScript versus video) and routed OpenDocument spreadsheets/presentations to Excel/PowerPoint.
- Added a version-1 to version-3 configuration migration that preserves renamed categories, custom icons and settings without restoring categories the user deleted.
- Added automated test coverage for media formats, DLL sorting, protected files, and settings migration.

## 1.5.0
- Existing source release; see repository history for prior features.


## 1.5.2 icon-theme update
- Added coordinated Glass and Minimal desktop folder icon families.
- Added This PC icons and separate Empty / Full Recycle Bin states for both icon families.
- Added Settings → Desktop Icons with persisted style and enable/disable controls.
- Added per-user Explorer icon registry backup and restoration.
- Preserved original full-colour application and game shortcut icons.


## 1.5.3 Aero Glass and Home quick controls
- Rebuilt Glass folder, This PC, and Recycle Bin artwork as layered Aero-style translucent icons inspired by Windows 7/8, with glossy reflections, bright beveled rims, highlights and depth.
- Added a Home-page master ON/OFF switch and a small expandable chevron for style and per-group controls.
- Applied This PC and Recycle Bin icons through both per-user Classes and Explorer CLSID registry locations, including separate Empty and Full values.
- Removed quotes from icon-location registry strings and added unique icon filenames to avoid stale Explorer cache entries.
- Added a separate backup for Explorer-specific registry values while retaining compatibility with the 1.5.2 backup format.
- Improved system-icon restoration so absent values do not create new empty registry keys.
