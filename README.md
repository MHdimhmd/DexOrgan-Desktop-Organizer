# DexOrgan — Desktop Organizer 

A C# / WinForms desktop application for Windows 10 and 11. The application is built using the C# compiler included with .NET Framework and does not require Visual Studio or any AI services.

## Getting Started

1. Extract the ZIP archive completely.
2. Run `build.bat` to build `dist\DexOrgan.exe`.
3. Run `test-safe.bat` first to test the organization process using a test desktop environment.
4. Launch `run.bat` or execute the generated EXE file.

Build logs are saved in `build.log`.

## Desktop Icon Themes

Use the `Desktop Icons` toggle on the main screen to enable or disable desktop icon customization. The small arrow next to it expands the detailed theme and category settings.

Two coordinated icon themes are available:

- **Aero Glass (Windows 7/8):** Inspired by the classic Windows Aero visual style, featuring translucent blue glass layers, glossy edges, light reflections, and dimensional shadows.
- **Minimal:** A clean, flat, monochrome black-and-white design with no gradients or glass effects.

The selected theme applies to desktop folders, This PC, and both Empty and Full Recycle Bin states. Minimal icons automatically switch between black and white to maintain contrast against the desktop wallpaper.

Custom icons can be assigned individually:

- **Categories:** Use the `ICO+` button next to each category and subcategory under `Settings > Categories`.
- **Applications and Games:** Use `Manage > Add ICO` for a category, or the individual `Add ICO` option in an application's details.

Custom application icons are saved independently. For `.lnk` and `.url` shortcuts, the selected icon is also applied directly to the shortcut. Original `.exe` files are never modified.

System desktop icons use settings specific to the current Windows user. Previous registry values are backed up for restoration.

## One-Button Organization

All organization tasks are initiated through a single button: `START ACTION`.

DexOrgan scans supported desktop application shortcuts, standalone executable files, and other desktop files, then generates one unified preview. No files are moved until the user explicitly confirms the operation.

- **Applications and Games:** Supported `.lnk` and `.url` shortcuts, along with standalone `.exe` files, are identified and organized into separate categories. Application installation directories are not scanned.

- **Media:** Photos such as JPG, PNG, AVIF, HEIC, and RAW; videos such as MP4, MKV, MTS, and M2TS; audio formats such as MP3, FLAC, OPUS, and AIFF; subtitles; design files; 3D models; and audio/video editing projects are assigned to dedicated destinations.

- **Programming:** Source code, project files, development tools, DLLs and libraries, scripts, and configuration files are categorized separately. The `.ts` extension is recognized as TypeScript and is not misclassified as a video file.

- **Office:** Word, Excel, and PowerPoint documents are organized, including OpenDocument formats such as `.ods` and `.odp`.

- **Installers:** Packages such as `.msi`, `.msp`, `.appx`, and `.msix` are organized under `Applications\Installers`.

- **Archives:** ZIP, RAR, 7Z, and multi-extension archives such as `.tar.gz` and `.tar.zst` are categorized.

- Unknown regular files are moved to `Folders\Other\Unknown Files`.
- Regular desktop folders are moved to `Folders\My Folders`.

Applications and games retain their original colorful icons by default. Custom icons are only applied when explicitly selected by the user. Executable files are never modified.

## Scope and Safety

- Only files and folders at the top level of the current user's desktop are examined. Personal folders and project directories are not recursively scanned.
- Application and game shortcuts, as well as standalone `.exe` files located directly on the desktop, are identified.
- Hidden and system files, symbolic links, online-only cloud placeholders, and protected Windows components such as `.sys`, `.drv`, `.cpl`, and `.efi` files are left untouched.
- Standalone DLL files located directly on the desktop are categorized under `Programming\Libraries`. DLL dependencies belonging to an application must remain alongside that application's files inside its own directory.
- Nothing is moved without user confirmation.
- Existing files are never overwritten. In case of a filename conflict, DexOrgan generates an alternative name such as `name (2).ext`.
- All file movements are recorded to support restoration and Undo.
- Cross-drive transfers are finalized only after copying and verifying the resulting file using SHA-256.

## Data Storage and Settings Migration

Settings, history, custom icons, and logs are stored in:

`%APPDATA%\DexOrgan\`

The configuration system has been upgraded to version 3. Icon themes and toggle states are stored in the configuration.

Version 1 configuration files are automatically migrated to version 3 on the first launch. Existing custom icons, category states, and previous settings are preserved.

## Tests

Run:

`tests\build_tests.bat`

The test suite covers:

- Detection of additional media formats.
- Multi-extension archive recognition.
- DLL classification.
- Configuration migration.
- Safe file movement.
- Undo operations.
- Application and game discovery.

## Known Limitations

The following features have not yet been implemented:

- Start Menu shortcut discovery.
- Application discovery through Windows Registry entries.
- Recursive scanning of personal folders.
