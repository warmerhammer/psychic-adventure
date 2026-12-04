# Architecture: the visual novel library

This file records the decisions behind the library. Later phases build on them; change a decision here first, then
the code.

## Domain term

- The item is a **visual novel**: `VisualNovel` / `Vn` in code. Don't call it a "novel", "game" or "comic" in UI
  strings. Store data keeps the store's own words where they name the store's concept (F95zone "games" category,
  Steam's `type: "game"`, the "Visual Novel" tag, Ren'Py's `game/` folder).
- Code identifiers that still use other words are listed under [Proposed renames](#proposed-renames). Risky renames
  need the owner's approval first.

## Settings

Two separate places, never mixed:

| Setting | Meaning | Default |
|---|---|---|
| `WatchFolders` | Inputs: folders browsers download into (JSON array). | the user's Downloads folder |
| `VnSyncDirectory` | The library root ("Visual novel sync directory"). | migrated from the old "Import destination" (`DefaultDownloadDirectory`) if set, else `%USERPROFILE%\Visual Novels` |
| `DefaultDestinationCollectionId` | Collection imports go to. Empty means Read Later. | Read Later |
| `ImportMode` | `Move` or `Copy`. | `Move` |
| `KeepArchiveAfterExtract` | `false` sends the archive to the Recycle Bin after extracting. | `false` |
| `WatchFoldersAddedAt` | JSON object: watch folder → when it was added. Only files that arrive after this are listed automatically. | `{}` (folders without a time are stamped "now" at startup) |
| `MaxExtractSizeGb` | An archive whose contents exceed this is refused. | `50` |

They use the existing settings mechanism: `GlobalContext.GetSetting` / `SetSetting` over `UserSettingsRepo.Settings`.
New settings are rows in `UserSettingValues (UserSettingsId, Key, Value)`, so adding one needs no `ALTER TABLE`.
Keys and defaults are in `Data/Enums/SettingsKeys.cs`; `ILibrarySettings` (`Services/Library/LibrarySettings.cs`)
gives typed access. The migration runs once, when no `VnSyncDirectory` row exists: the chosen folder is saved, so a
later change of default never moves the library.

## The filesystem is the source of truth

```
<SyncDir>/
  Read Later/                 .vncollection.json { id, isSystem: true }
    Some Visual Novel/        .vnlib.json        { id, title, sourceIds, engine, executableRelativePath, importedAt }
    Another One.url           [InternetShortcut] URL=steam://rungameid/<appid>  +  [VnLibrary] Id=<GUID>
  Romance/                    .vncollection.json { id, isSystem: false }
    ...
```

- Exactly one collection level: `<SyncDir>/<Collection>/<entry>`. A folder directly in the sync directory is a
  collection, unless it looks like a visual novel (it has a `.vnlib.json`, an `.exe` or a `renpy` folder). Such a
  folder is listed as *unsorted* and left untouched. No marker is written into it, which matters when an old import
  folder full of games becomes the sync directory.
- Folders and files whose names start with `.`, or that are Hidden or System, are skipped.
- Each collection folder has a hidden `.vncollection.json`: `{ "id": GUID, "isSystem": bool }`. A missing one is
  created.
- An entry is one of two kinds:
  - **Local VN**: a folder with a hidden `.vnlib.json` sidecar:
    `{ id, title, sourceIds { vndb, steam, itch, f95 } (all optional), engine, executableRelativePath, importedAt }`.
    A missing sidecar is created with a best-guess title from the folder name ("Some_Game-0.5.2-pc" gives
    "Some Game"). Fields the app doesn't know are kept when it rewrites the file.
  - **Steam link**: a standard Windows Internet Shortcut `<Title>.url` whose `[InternetShortcut]` URL is
    `steam://rungameid/<appid>`, plus a custom `[VnLibrary]` section with `Id=<GUID>` (Windows ignores unknown
    sections, so double-clicking still launches the game). Any `.url` in a collection that points to
    `steam://rungameid/<appid>` is a Steam link; a missing `[VnLibrary] Id` is added. Only that line is written:
    the rest of the file stays byte-for-byte the same. Display title is the file name without `.url`. Other
    `.url` files are ignored.
- **Identity follows the sidecar or the `[VnLibrary] Id`**, so moves and renames made outside the app keep metadata.
  A copy made in Explorer carries the same id. The item at the id's previous path keeps it (else the first by path),
  and the copy gets a new id written to its file.
- **A visual novel (local or Steam app) lives in at most one collection.** Placing a Steam app that is already linked
  moves its link. If Explorer leaves two links to one app, only one is listed. The extra file is left on disk and
  logged.

## Read Later

- A system collection "Read Later" (`isSystem: true`) is created at startup if missing.
- It is tracked by **id, not name**: renaming it (in the app or in Explorer) keeps it the system collection and the
  default import destination.
- It can be renamed but **not deleted** from the app. If it is deleted outside the app, it is recreated with the same
  id. If a copy makes a second system marker, the copy is demoted.
- It is the default import destination (`DefaultDestinationCollectionId` empty).

## Steam

- Steam-installed games are read from the Steam library (`Services/Steam/SteamLibrary.cs`) and **never moved or
  modified**.
- A read-only "Steam" section lists installed Steam visual novels *(later phase)*.
- Placing one in a collection creates a Steam link file there (`LibraryService.PlaceSteamAppAsync`). Removing it from a
  collection deletes only the link file (`RemoveSteamLinkAsync`).

## Ownership *(later phase)*

A visual novel counts as **in library** if it is a local VN in the sync directory or is installed through Steam.
Every visual novel card in the app shows the same ownership badge, from one shared source.

## Keys

The VNDB id is the preferred key for a visual novel (`v17`). Without one, a source-specific key: `steam:<appid>`,
`itch:<url>`, `f95:<threadId>`. A local VN with no known source uses `local:<library GUID>`. See
`DataModels/Library/VnKey.cs`.

## Link policy

Every external link goes through `Services/Library/LinkPolicy.cs`:

- The developer's official link is always preferred, in this order: Steam, itch.io, Patreon / SubscribeStar, then
  the developer's website. After those come other stores, other sites, VNDB, and F95zone threads.
- F95zone links point only to thread pages (`f95zone.to/threads/...`), normalized to the thread itself (no page,
  post or query). Masked links, attachments, forums and members pages are rejected.
- Direct links to file hosts (mega, pixeldrain, gofile, mediafire, workupload, Google Drive, Dropbox and similar) are
  **never stored or shown**.
- Only `http` / `https`. Links with credentials are rejected.

## Wishlist and other metadata

- The **wishlist is never changed automatically**. Only the user adds or removes entries: not an import, not a
  purchase, not a sync.
- Metadata the filesystem doesn't hold (notes, ratings, reviews, wishlist, import history) lives in local storage
  (the app's SQLite database), **keyed by `VnKey`**, behind interfaces in
  `Interfaces/Library/ILibraryMetadataRepos.cs` (`IVnNotesRepo`, `IVnRatingsRepo`, `IVnReviewsRepo`, `IWishlistRepo`,
  `IImportHistoryRepo`) so a backend can replace them later. Implementations are a later phase.
- Exception: **play time** (and the saved scenes tied to it) lives in the existing `AVN` table, one row per library
  entry with **`AVNId` = the entry's id** (see "Play time and saved scenes" below).

## Opening a visual novel

Library "Open" means **launch**, through `IVnLauncher`, and only ever from a user click (Play). The default
`VnLauncher`:

- Steam link: shell-executes the `.url`, so Steam handles `steam://rungameid/…`.
- Local VN: runs `executableRelativePath` from the sidecar with the executable's own folder as the working directory.
  If it's missing or gone, it asks once with a file picker (`IExecutablePicker`) that opens in the VN folder with the
  best guess preselected. The guess is a Ren'Py `<name>.exe` next to `<name>.py`, or a Godot `<name>.exe` next to
  `<name>.pck`, searched to one folder level down, skipping helpers such as crash handlers and redistributables. The
  choice must be inside the VN folder. It's saved to the sidecar together with the detected engine, so the user isn't
  asked again. Cancelling launches nothing and saves nothing.
- It tracks the processes it started (`IsRunning`), so a running VN isn't moved.

A custom reader will plug in behind the same interface later.

## LibraryService

`Services/Library/LibraryService.cs` (singleton, started from `App.OnStartup`):

- Scans the sync directory into `Collections` (`ObservableCollection<LibraryCollection>`, each with `Entries`) and
  `UnsortedFolders`. Read Later comes first, then collections by name; entries are sorted by title.
- Every change runs a full scan of the two library levels and applies the difference on the UI thread
  (`IUiDispatcher`), reusing objects by id. The scan is idempotent, so no event sequence can produce duplicates. Scans
  and operations are serialized.
- `FileSystemWatcher` on the sync directory (`IncludeSubdirectories`, `InternalBufferSize` 64 KB) with a 500 ms
  debounce. Only depth 1 and 2 changes and depth 3 sidecars count, so saves a running visual novel writes don't
  trigger scans. `Error` (buffer overflow, folder gone) triggers a full rescan and a new watcher.
- Paths touched by its own operations are suppressed for 2 s, so they cause no extra scan or flicker.
- Operations: `CreateCollectionAsync`, `RenameCollectionAsync`, `DeleteCollectionAsync` (empty, non-system only),
  `MoveEntryAsync`, `RenameEntryAsync` (both kinds; a local VN's sidecar title follows), `PlaceSteamAppAsync`,
  `RemoveSteamLinkAsync`. Names are sanitized (invalid characters, reserved device names, trailing dots) and made
  unique with " (2)", " (3)", ... Case-only renames work.

Phase 2 additions:

- `MoveEntriesAsync(ids, collection, isBusy)` moves several entries. Each move either completes or doesn't happen
  (a single directory or file rename), and failures are reported per entry: running, or a file in use. The rest still
  move.
- `ValidateCollectionName` (inline error text), `IsCollectionEmpty` (any file but the marker counts, including
  `.url` files that aren't Steam links), and `SetExecutableAsync`.
- `RemoveSteamLinkAsync` sends the `.url` to the Recycle Bin through `IRecycleBin` (`SHFileOperation` with undo).
  Local VNs are never deleted from the app.

### Play time and saved scenes

- `LibraryAvnSync` keeps one `AVN` row per library entry (`AVNId` = entry id, `GameFolder` = the entry's folder or
  `.url`): rows are created for new entries, follow renames and moves, and are deleted when the entry leaves the
  library. It runs at startup and after every `LibraryService.Changed`. It deletes only rows whose folder is inside the
  sync directory, and never when the sync directory is missing or the scan is empty. Older import rows are untouched.
- `VnLauncher` starts a local VN's `.exe` through `VnProcessService.StartVn(entryId, exe)`: the session is added to
  `AVN.Playtime` (seconds) and `LastOpenedAtUtc` on exit, and Ren'Py saves are captured as saved scenes
  (`FavoritesBridge`, with the player's consent). `VnProcessService` tracks one VN at a time; a second VN started
  meanwhile (and HTML VNs) launches untracked. Steam links keep their play time in Steam.
- `VnTableRepo.SyncLibraryAvnsAsync` runs on its own connection: `SqliteConnectionFactory` shares one connection
  among all repos, so a transaction there would catch other commands.

Tests: `ImageViewer_AVN.Tests` (xUnit). `PlaytimeTests` cover the AVN rows. `RealGameLaunchTests` launch real games and are skipped unless
`VNLIB_REAL_GAMES` points at a games folder. They write nothing into it and close the games again.

## Library page

`View/Library/LibraryShell.xaml` + `ViewModels/Workspaces/Library/LibraryShellViewModel.cs`. This page replaces the
old cover gallery and page view; the old Saved Scenes UI went with them and can be recovered from git history.

- **Left nav**: a flat, multi-select `ListBox` of collection rows plus entry rows for the expanded collections.
  Read Later comes first, then the rest by name. Each row has a count badge, and Steam links get a Steam glyph. Row view models are
  kept by id across rescans, so selection and expanded state survive changes made in Explorer.
- **Collections**: "+ New collection" and rename (F2, double-click, context menu) are inline, with validation errors
  shown under the box. Delete is offered only for an empty collection other than Read Later; otherwise the item is
  disabled and its tooltip says why.
- **Moving**: drag one or more entries onto a collection row (or onto any entry in it), or use the right-click "Move to" submenu.
  The selection can span collections. Failures appear in a non-blocking message bar.
- **Main area**: a collection shows its entries; a visual novel shows Play, Show in Explorer, Choose program… (local)
  or Remove from collection (Steam link), and where it is and what it launches.

## Import Manager

Rebuilt in phase 3. It turns finished downloads into library entries. It has no Wishlist (the wishlist is library
metadata, see above), and it no longer lists Steam installs, torrents or comics, or extracts .rpa archives and covers.
Old `ImportIntent` rows stay in the database but are not shown.

**Page** (`View/ImportManager/ImportManager_claude.xaml`, `ImportManagerViewModel`):
- **Settings strip:** the sync directory (Change… / open), the watch folders (popup: Scan now per folder, remove, Add
  folder…), and the default destination.
- **New tab:** Name with a ZIP/7Z/RAR badge, Size, Detected, Destination (per row), Status, and Actions (Import,
  Cancel, Show in Explorer, Dismiss). Multi-select gives the bulk Set destination / Import selected / Dismiss bar.
  Every destination dropdown ends with "+ New collection…", which opens an inline name box; the row's choice reverts
  until the collection exists. A watch folder inside the sync directory (or the reverse) is refused.
- **History tab:** what was imported, when, where to, and the engine, with Show in Library (`NavigateTo("Library")` +
  `ShowLibraryEntry`) and Open folder.

**Watching** (`Services/Import`):
- `ImportWatcher` runs one `FileSystemWatcher` per watch folder (top level only).
- `ImportFiles` decides what counts. Archives are .zip/.7z/.rar. Installers are .exe/.msi, shown as "Installer: run
  manually" and never run. Partial downloads (`.crdownload .part .partial .tmp .opdownload .download`, `~$` names, and
  a file with a partial sibling, as Firefox leaves) are ignored.
- `FileStability` treats a file as complete when its size is the same twice, 2 s apart, and it opens with exclusive
  read.
- `ImportQueue` lists files that arrived after their folder's `WatchFoldersAddedAt`. Scan folders now lists older ones,
  and Add archive… lists any file.
- A file that is dismissed or imported is remembered by path + size + modified time (`ImportSeenFiles`), so a kept
  archive isn't listed again. A changed file with the same name is new.
- The watching starts with the app (`App.StartLibraryAsync`), after the library's first scan
  (`LibraryService.WhenStarted`). The in-app browser's download panel also sends `QueueImportFile(path)` when a
  download finishes, so it is listed even outside a watch folder.

**Pipeline** (`ArchiveImporter`, SharpCompress; one import at a time):
1. **Refuse up front:** multi-part names (`.part1.rar`, `.r00`, `.z01`, `.7z.001`), password-protected archives,
   damaged ones and split volumes. These become *Needs attention* with a reason.
2. **Extract to staging** at `<sync>/.vnimport/<id>`. It is hidden, and dot-folders are ignored by the library and its
   watcher.
3. **Safety checks:**
   - Every entry's target path is validated before anything is written. Absolute paths, `..` escapes, drive or
     stream names (`:`), reserved device names (`CON`, `NUL`, …) and links reject the whole archive ("isn't safe to
     import").
   - The declared size is checked against `MaxExtractSizeGb` and the free space (plus 1 GB). The bytes actually
     written are counted against both while extracting.
   - The archive's `Zone.Identifier` (mark of the web) is copied onto runnable files (.exe .dll .bat .cmd …).
   - Nothing is ever run.
4. **Flatten:** a single top-level folder becomes the entry (ignoring `__MACOSX`, `.DS_Store`, `Thumbs.db`,
   `desktop.ini`). Loose files go into a folder named after the archive.
5. **Detect** with `VnDetector`, which covers Ren'Py, Godot (including an embedded `GDPC` pack), Unity, RPG Maker
   MV/MZ/VX Ace, TyranoBuilder, KiriKiri and HTML:
   - It looks at the folder and one level down.
   - A program that belongs to an engine is preferred, then the one named like the folder, then the shallowest one.
   - Helpers (uninstallers, crash handlers, redistributables, Python) are skipped.
   - `VnLauncher` uses the same detector.
6. **Add to the library:** write `.vnlib.json` (title from the archive name without version/platform suffixes), then
   `LibraryService.AddStagedEntryAsync` moves it into the collection, using "Name (2)" on a clash. The library shows
   it straight away.
7. **The archive:** Move mode sends it to the Recycle Bin, or keeps it when `KeepArchiveAfterExtract` is set. Copy mode
   leaves it where it is.
8. **Cancel or failure:** staging is deleted. A cancelled row goes back to Ready; a failed one shows *Needs attention*.
   Leftover staging folders are removed at startup.

**Tables** (`schema.sql`, `SqliteImportStore`):
- `ImportSeenFiles (Path, Size, ModifiedTicks, Reason, SeenUtc)`.
- `ImportHistory (Id, VnKey, LibraryEntryId, Title, SourcePath, DestinationPath, Engine, Outcome, FailureReason,
  AtUtc)`. The History tab shows the latest 500 rows with Outcome Imported.

RAR shares SharpCompress's reader path with ZIP, but it has not been tried with real .rar files.

## Proposed renames

Done (code only; no stored data changed):

| Was | Now |
|---|---|
| `GameProcessService`, `StartGame`, `GameExited`, `OnGameExited`, `FindGameExecutable` | `VnProcessService`, `StartVn`, `VnExited`, `OnVnExited`, `FindVnExecutable` |
| `GameAssetLayout` | `VnAssetLayout` |
| `AvnTableRepo` | `VnTableRepo` |
| `ImageViewerBook` (`DataModels/ImageViewer_Book.cs`) | `VisualNovel` (`DataModels/VisualNovel.cs`) |

Deferred to the phase that moves the import pipeline to `VnSyncDirectory`, which changes these tables anyway, so a
single migration covers both:

| Current | Proposed | Risk |
|---|---|---|
| `GameFolder` (`VisualNovel`, `ImportIntent`) | `VnFolder` | **high**: also a column in `AVN`, `ExtractedAssets`, `ImportIntents` |
| table `AVN`, columns `AVNId` | `VisualNovels`, `VnId` | **high**: needs a data migration; `VnId` already names VNDB ids in the catalog tables |
| `SettingsIv` | `SettingsKeys` (merge) | medium: see the note below |

Note: `UserSettingsRepo.Settings` is keyed by `object`. `GetSetting(SettingsIv.DefaultDownloadDirectory)` (enum key)
and `SetSetting("DefaultDownloadDirectory", ...)` (string key) are different entries. So `ExtractZipService` always
extracts to the enum entry's default (Downloads), not to the folder chosen in the Import Manager. That is left as is
for now, because the import pipeline moves to `VnSyncDirectory` in a later phase.
