# DexOrgan — Desktop Organizer 1.5.5

C# 5 / WinForms app for Windows 10 and 11. It builds with the C# compiler included in Windows/.NET Framework 4.x; no Visual Studio dependency and no AI service are required.

## Start
1. Extract the complete source ZIP.
2. Run `build.bat` to create `dist\DexOrgan.exe`.
3. Run `test-safe.bat` to exercise the organizer against a temporary sample Desktop.
4. Run `run.bat` or launch the EXE.

Build output and errors are recorded in `build.log`.

## Organization Scope and Restore Points

The Home screen includes an **Organization Folder** selector directly below `START ACTION`. It defaults to the current user's Desktop. Use **Browse** to choose another folder; the selection is saved and reused on the next launch. File and media scanning and their `Folders` destinations use the selected folder. Application and game shortcut discovery remains Desktop-based.

A **Restore Point** section is also available on the Home screen. You can create a manual restore point at any time. DexOrgan also creates one automatically immediately before each `START ACTION` workflow. The restore point records history boundaries for file/media moves and application/game shortcut moves. **Restore** rolls back DexOrgan operations recorded after that point, in reverse order, while preserving files when the original location is occupied or the moved item has changed. This is a rollback of DexOrgan-recorded operations, not a full-volume Windows backup.


## Desktop icon themes
The Home page has a master `Desktop icons` ON/OFF switch. Its small chevron expands the detailed controls: **Aero Glass (Windows 7/8)** or **Minimal**, plus separate switches for category folders and This PC / Recycle Bin. Settings → Desktop Icons exposes the same controls.

Aero Glass uses translucent blue layers, beveled bright rims, specular reflections, glass highlights and soft depth, inspired by Windows 7/8 Aero. Minimal is strictly black-and-white, flat and uncluttered: no blue, gradients or glass effects. Its black/white contrast adapts to the desktop wallpaper. Both styles generate distinct ICO artwork for folders, This PC and Empty / Full Recycle Bin states. Explorer chooses the Recycle Bin state automatically.

This PC and Recycle Bin are overridden through current-user Explorer registry keys; administrator rights are not required. Original values are backed up before applying and restored when the feature is disabled or restored. If Explorer temporarily retains an old cached icon, refresh the desktop or sign out and back in once. Use ICO+ beside any file category/subcategory in Settings → Categories. In Applications or Games, use Manage → Add ICO for a category, or expand an individual app/game card and choose Add ICO. Assignments persist across scans. Custom icons are applied to supported .lnk/.url shortcuts; EXE binaries are never edited.

## One-button workflow
`START ACTION` discovers and classifies application/game shortcuts and loose `.exe` files, scans loose Desktop files, then shows one combined preview. Nothing moves until the user confirms. Applications, games, media and other files are handled by this single action.

- Applications and games: shortcuts (`.lnk`, supported `.url`) and loose `.exe` files are recognized into their separate category folders. Installed program directories are not scanned.
- Media files are stored under `Desktop\\Folders\\Media` (Photos, Videos, Music, and the other media subfolders). The `Folders` root, `Media` category, and every category/subcategory receive a folder icon; missing or blank icon values fall back to the standard folder glyph.
- Media: common photo formats (JPG, PNG, AVIF, HEIC, camera RAW), video (MP4, MKV, MTS, M2TS), audio (MP3, FLAC, OPUS, AIFF), subtitles, creative assets, 3D models, and audio/video project files each have a dedicated destination.
- Programming: source code, development project files, DLLs and other libraries, plus scripts/configuration files are separated. `.ts` is treated as TypeScript source rather than video.
- Office: Word, Excel and PowerPoint formats are separated, including OpenDocument spreadsheets and presentations such as `.ods` and `.odp`.
- Applications\Installers: Windows installer packages such as `.msi`, `.msp`, `.appx` and `.msix` are categorized.
- Archives: ZIP, RAR, 7Z and compound archives such as `.tar.gz` and `.tar.zst` are categorized.
- Unrecognized ordinary files go to `Folders\Other\Unknown Files`; ordinary Desktop folders go to `Folders\My Folders`.

Application and game shortcuts retain their original full-colour icons by default. Users can assign a separate custom ICO to any individual item. DexOrgan applies the selected Glass or Minimal icon family to category folders. On first launch after upgrading from an older build, it restores any shortcut icons that an older build had changed to monochrome.

## Scope and safety
- File scanning reads the top level of the current user's Desktop. It does not recurse into existing personal folders, so project folders and installed application directories are left intact.
- Application/game discovery also reads supported shortcuts and loose `.exe` files on the Desktop and shared Public Desktop.
- Hidden/system files, reparse points and cloud-only placeholders, plus protected operating-system components such as `.sys`, `.drv`, `.cpl` and `.efi`, stay untouched.
- DLLs are categorized as programming libraries when they are loose on the Desktop. Do not place an application's required side-by-side DLLs loose on the Desktop; keep dependencies together inside their application folder.
- Nothing moves without confirmation. No file is overwritten; collisions are renamed `name (2).ext`.
- Every move is recorded for restore/undo. Cross-volume moves are copied, SHA-256 verified, and only then is the source removed.

## Data
`%APPDATA%\DexOrgan` stores configuration, history, icons and logs. Existing version-1 configuration files are upgraded to version 3 while preserving custom category icons, enabled states and existing settings.

## Desktop icon suite and custom ICOs (1.5.4)
The Home page now has a master ON/OFF switch for desktop icons. Its small chevron expands detailed controls: choose Aero Glass (inspired by the layered glossy Windows 7/8 glass aesthetic) or Minimal, then independently enable category-folder icons and the This PC / Recycle Bin system icons.

Aero Glass uses translucent blue layers, beveled bright rims, specular reflections, glass highlights and soft depth. Minimal is strictly monochrome black-and-white with simple flat outlines and no gradients. Both styles generate distinct multi-size ICO files for category folders, This PC, and both Empty / Full Recycle Bin states. Explorer chooses the Recycle Bin state automatically. Use ICO+ to assign custom icons to individual file categories/subcategories, and Add ICO on each application/game card to personalize that item. Supported .lnk/.url shortcuts receive the icon; EXE files are not modified.

This PC and Recycle Bin are overridden through current-user Explorer registry keys; administrator rights are not required. Original values are backed up before applying and restored when the feature is disabled or restored. If Explorer temporarily retains an old cached icon, refresh the desktop or sign out and back in once.

## Tests
Run `tests\build_tests.bat`. It covers classification, modern media formats, compound archive suffixes, DLL handling, config migration, safe moves, undo and application/game shortcut discovery.

## Not implemented
Start Menu/Registry shortcut discovery and recursive scanning inside existing user folders.
