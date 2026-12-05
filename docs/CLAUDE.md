# CLAUDE.md

WPF desktop app (.NET 9, `net9.0-windows10.0.17763.0`, MVVM) for managing a local library of visual novels (VNs): browsing a catalog, importing downloads, organizing collections, and reading installed Steam games.

## Read first
- `docs/ARCHITECTURE.md` is the source of truth for design decisions. Read it before planning any change, and update it when a decision changes.
- Follow the existing patterns (MVVM, DI registration, settings persistence, shared VN card). Don't introduce new frameworks or libraries without asking.

## Build and test
```bash
dotnet restore <Solution>.sln -p:EnableWindowsTargeting=true
dotnet build <Solution>.sln -p:EnableWindowsTargeting=true
dotnet test  <Solution>.sln -p:EnableWindowsTargeting=true   # see limits below
dotnet test  ImageViewer_AVN.Core.Tests                        # runs on Linux too
```

### Cloud session limits (Linux sandbox)
- The app **cannot run** here. WPF needs Windows, so there is no UI testing, no XAML designer, and no running the app.
- `dotnet build` should succeed and is the minimum bar for every change. Fix all new errors and don't add new warnings.
- Tests that target `net9.0-windows*` or touch WPF types won't run on Linux. Put new logic (file-system scanning, sidecar parsing, archive extraction, matching, link policy) in classes with no WPF dependency so they can be unit tested here.
- `ImageViewer_AVN.Core.Tests` (plain `net9.0`) is the test project that runs here. It compiles the app's WPF-free folders itself (listed in its `.csproj`) and links WPF-free test files from `ImageViewer_AVN.Tests`, so those tests run on both Windows and Linux. To cover new logic here, put its tests in a WPF-free test file and link that file in, and add its source folder to the project's `Compile Include` list if it isn't there. If an app file in those folders needs WPF, move the WPF part into its own file and add that file to `Compile Remove` (as with `WpfUiDispatcher.cs`).
- Linux file names are case-sensitive and allow characters Windows forbids. Write file-name rules explicitly (see `LibraryNames`) instead of relying on `Path.GetInvalidFileNameChars()`, and guard assertions that depend on Windows file-system behavior with `OperatingSystem.IsWindows()`.
- At the end of a task, list what needs manual checking on Windows (screens, flows, edge cases) so the user can test it in Rider.

## Domain rules (don't break these)
- Use the term "visual novel" (`VisualNovel` / `Vn` in code), never "novel", "game" or "comic" for the item.
- The file system is the source of truth for the library: `<SyncDir>/<Collection>/<entry>`, with exactly one collection level.
  - Local VN = folder + hidden `.vnlib.json` sidecar. Steam link = `<Title>.url` with `steam://rungameid/<appid>` and a `[VnLibrary] Id=` section.
  - Collections have a hidden `.vncollection.json`. The system collection "Read Later" is tracked by id. It can be renamed but never deleted.
- **Never delete or overwrite user data** in the Visual novel sync directory or user settings. The local database may be dropped and rebuilt (pre-release), but bump the schema version.
- **Never execute** anything downloaded or imported. Installers (`.exe`/`.msi`) show as "installer: run manually".
- Archive extraction: block zip-slip paths, cap total size, keep the Mark of the Web on extracted executables, flatten a single top-level folder, and mark password-protected or multi-part archives as Needs attention.
- Steam games are read-only. Never move or modify Steam install folders.
- Link policy: show the developer's official link first. F95Zone links go to thread pages only. Never show direct file-host links.
- Wishlist entries are never removed or changed automatically. Matches against the wishlist or catalog are suggestions the user must confirm.

## Redesign status
- [x] Phase 1: Foundation (architecture doc, sidecars, settings, schema version)
- [x] Phase 2: Library and collections
- [x] Phase 3: Import Manager (watch folders, New tab, extraction, destinations)
- [ ] Phase 4: Steam library reader and Steam links ← built on `claude/phase-4-steam-library`, waiting for Windows testing
- [ ] Phase 5: Store cards and the visual novel details page ← built on `claude/phase-5-store-cards-details`, waiting for Windows testing
- [ ] Phase 6: Wishlist page and matching downloads ← built on `claude/phase-6-wishlist-page`, waiting for Windows testing
- [ ] Phase 7: Shared reviews and backend (not yet specified)

Update this checklist when a phase is merged.

## Workflow
- Explore and propose a plan before editing. Ask before risky renames or schema changes.
- Keep commits small and focused, with a clear message per logical step.
- Don't commit secrets, local databases, `bin/`, `obj/` or `.idea/`.
