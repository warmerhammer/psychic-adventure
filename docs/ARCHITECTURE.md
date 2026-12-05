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
| `SteamLibraryEnabled` | Read the Steam library. Off hides every Steam UI; Steam links in collections still show. | `true` |
| `SteamPath` | Steam's folder, when the registry doesn't know it. Empty means detect it. | empty |
| `SteamAutoAddNewVns` | Newly installed Steam visual novels get a link in the default destination. | `false` |
| `SteamAutoAddEnabledAt` | When auto-add was turned on: only installs first seen after this are added. | empty |
| `WishlistHideOwned` | The Wishlist page's "Hide VNs I already have" toggle (`IWishlistPageSettings`). | `false` |
| `StoreFiltersOpen` | The store browser's filters toggle: the filter row stays open on every store page until turned off. | `false` |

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

Steam's folders are **only read, never moved or modified**. Everything is in `Services/Steam/`.

- **Finding Steam**: `SteamLibrary.FindSteamPath()` reads `HKCU\Software\Valve\Steam` `SteamPath`, then
  `HKLM\SOFTWARE\WOW6432Node\Valve\Steam` `InstallPath`. The `SteamPath` setting overrides it. A path counts only if it
  has a `steamapps` folder. Not found (or the setting off): the Steam section and badges' Steam part are hidden, quietly.
- **Reading**: `SteamFiles` parses `steamapps/libraryfolders.vdf` (old and new formats) and every library's
  `appmanifest_*.acf` with the small `VdfParser` (no package). An app is installed only when `StateFlags` has
  `FullyInstalled` (4); its folder is `<library>/steamapps/common/<installdir>`. `SteamAppFilter` drops tools
  (redistributables, Proton, Steam Linux Runtime, SteamVR).
- **Watching**: `SteamLibraryService` watches each library's `steamapps` folder for manifest changes (debounced, 1 s)
  and offers "Refresh Steam library". A finished catalog sync (`CatalogUpdatedMessage`) reloads which apps are visual novels.
- **Which apps are visual novels**: an app is one if the catalog lists it (`SteamGames`, `VndbSteamLinks`), the user
  marked it ("This is a visual novel" / "Not a visual novel", stored in `SteamVnOverrides`), or it is linked in a
  collection (a link always counts). The rest are under "Other Steam games".
- **Steam section**: read-only rows below the collections on the Library page (`SteamRows.cs`), with a count badge.
  Each row says which collection it is linked in. Rows can be dragged onto a collection, or added with "Add to
  collection" (then "Move to"); they accept no drops and can't be renamed, moved or deleted.
- **Steam links**: placing an app writes `<Title>.url` (`URL=steam://rungameid/<appid>`, `IconFile` = the game's exe
  when the path is Latin-1, and `[VnLibrary] Id`) through `LibraryService.PlaceSteamAppAsync`. An app is linked in at
  most one collection: adding it elsewhere moves the link. Removing it sends only the link file to the Recycle Bin.
  A link whose game isn't installed is grayed, says "Not installed" and offers "Install via Steam" (`steam://install/<appid>`).
- **Auto-add** (off by default): apps first seen after the setting was turned on (`SteamSeenApps` records when each
  app was first seen; the very first read only records) that are visual novels and not linked get a link in the
  default destination, once. Removing that link doesn't bring it back.
- **Settings** are in the Import Manager's settings strip (`SteamSettingsViewModel`), so they're reachable when Steam
  isn't found.

## Ownership

A visual novel counts as **in library** if it is a local visual novel in the sync directory or is installed through
Steam (a Steam link to a game that isn't installed doesn't count). `IVnOwnershipService`
(`Services/Library/VnOwnership.cs`) answers `GetOwnership(ids)` with the collections and Steam, and raises `Changed`
when the library or Steam changes. Ids are matched across sources through the catalog (Steam app ↔ VNDB ↔ F95 thread).

Every visual novel card shows the same badge, `View/Components/VnOwnershipBadge`: bind any ids the card knows
(`VndbId`, `SteamAppId`, `F95ThreadId`, `ItchUrl` or `VnKey`). It is hidden unless owned; the tooltip says where
("In library: Read Later", "Installed on Steam", "Installed on Steam, in: Favorites").

## Keys

The VNDB id is the preferred key for a visual novel (`v17`). Without one, a source-specific key: `steam:<appid>`,
`itch:<url>`, `f95:<threadId>`. A local VN with no known source uses `local:<library GUID>`. See
`DataModels/Library/VnKey.cs`.

## Link policy

Every external link goes through `Services/Library/LinkPolicy.cs`:

- The developer's official link is always preferred, in this order: Steam, itch.io, Patreon / SubscribeStar, then
  the developer's website. After those come other stores, other sites, F95zone threads, and VNDB.
- F95zone links point only to thread pages (`f95zone.to/threads/...`), normalized to the thread itself (no page,
  post or query). Masked links, attachments, forums and members pages are rejected.
- Direct links to file hosts (mega, pixeldrain, gofile, mediafire, workupload, Google Drive, Dropbox and similar) are
  **never stored or shown**.
- Only `http` / `https`. Links with credentials are rejected.

`Services/Library/VnLinks.cs` applies the policy to a visual novel: `BestAsync` is what a card's "Get ↗" opens in the
default browser (official link first, looking up VNDB store links only as needed, then the F95zone thread, then VNDB),
and `AllAsync` is the details page's Sources list.

## Wishlist and other metadata

- The **wishlist is never changed automatically**. Only the user adds or removes entries: not an import, not a
  purchase, not a sync.
- Metadata the filesystem doesn't hold lives in the app's SQLite database (`Data/Database/schema.sql`), **keyed by
  `VnKey`**, behind interfaces so a backend can replace it later:
  - `IWishlistService` (`Services/Library/Wishlist.cs`, table `Wishlist`): `{ vnKey, title, coverUrl, sourceIds,
    addedAt }`; add, remove, contains, list (newest first). Raises `Changed` so open pages update their cards.
  - `IReviewService` (`Services/Library/Reviews.cs`): the user's own 1–5 rating and private notes (table
    `VnPersonal`), and reviews (table `VnReviews`). `LocalReviewService` seeds three **sample** reviews per visual
    novel the first time they are listed (made-up `SampleReader_NN` authors, text starting "Sample review:",
    `IsSample = 1`) until shared reviews exist (Phase 7).
  - Import history stays in `Interfaces/Library/ILibraryMetadataRepos.cs` (`IImportHistoryRepo`).
- Exception: **play time** (and the saved scenes tied to it) lives in the existing `AVN` table, one row per library
  entry with **`AVNId` = the entry's id** (see "Play time and saved scenes" below).

## Wishlist page

- `WishlistViewModel` + `View/Browser/WishlistPage.xaml`, opened from the heart button (with a count badge) in the
  store browser's header. The store browser is also the home page, so this one button covers both.
- Each entry is a shared `VnCard`: the catalog's card when it has the title (`CatalogRepo.GetCardsAsync`, VNDB id
  first, then the F95zone thread, then the Steam app), else a card built from the stored entry. The ownership badge
  is live, so an imported or Steam-installed visual novel shows it while it stays on the wishlist.
- Under each card: a select box, the date added and Remove. The toolbar has a search box (title and developer), sort
  (date added, newest first / title / owned first), "Hide VNs I already have" (off by default, saved) and
  "Remove selected". The empty state points to the store browser.
- The page follows `IWishlistService.Changed` and `IVnOwnershipService.Changed`, so adding or removing on the details
  page shows straight away. Only the user's clicks remove entries.

## Matching downloads to titles

- `Services/Import/DownloadMatching.cs`, WPF-free and tested on Linux:
  - `DownloadNames` cleans a file name: archive extensions, brackets, versions (`v0.9.1`, `1.2.3a`), build words
    (pc, win, linux, mac, market, final, public, x64, …), camel case and separators.
  - `TitleSimilarity.Score` compares the file's words with a title (run-together forms, containment, fuzzy word
    overlap, and "every title word is in the file name"). `Threshold` is 0.75.
  - `DownloadMatcher.SuggestAsync` returns the best wishlist entry at or above the threshold, else the best catalog
    title (`SqliteCatalogTitleSearch`: VNDB title keys and titles, unmatched F95zone threads and Steam games).
- **Never applied silently.** `ImportQueue` stores the result as the row's `Suggestion`. Only `Match`, set by
  Accept, Change (the title picker) or "Link to a title…", is used by the import. Clear drops both.
- On import with a `Match`, `LibraryService.LinkToTitleAsync` writes the title and source ids into the new entry's
  `.vnlib.json` (the folder keeps its name), and the history record gets the match's `VnKey`, title and a note
  ("Matched wishlist entry: …" / "Matched catalog entry: …"). The wishlist entry stays.
- Suggestions and confirmed matches live only in memory: after a restart the row is suggested again.
- **Title picker** (`IVnTitlePicker`, `WpfVnTitlePicker` → `View/Browser/VnTitlePickerWindow.xaml`,
  `VnTitlePickerViewModel`): a modal window with a search box, "From your wishlist" then "From the catalog" as
  shared cards. The catalog's own search runs first; when it finds nothing, the matcher's word search does. Clicking
  a card picks it; Cancel or Esc changes nothing.
- **Library:** a local visual novel's details panel shows "Linked to" (its ids) and "Link to a title…" /
  "Change linked title…", which uses the same picker and `LinkToTitleAsync`.

## Visual novel cards and the details page

- **One card everywhere**: `View/Components/VnCard` (`VnCard.cs`, styles and templates in `VnCard.xaml`, merged in
  `App.xaml`). Its DataContext is a `VnStoreItem`; `Layout` is `Grid` (16:9 cover on top) or `Row` (list view).
  The page passes itself as `Host`, an `IVnCardHost` (`ViewModels/Workspaces/Browser/VnCardActions.cs`) whose
  commands handle the card's clicks. Each card shows the ownership badge (live), an "On Wishlist" badge, a star
  toggle. "Get ↗" is hidden for now (its command and template are kept). A click anywhere else opens the details page. Middle-click, or the right-click menu, opens the
  card's own page (F95zone thread, VNDB, Steam) in a new tab or window. Hovering a site link shows that site's main
  image (looked up on first hover when the catalog doesn't have it, `VnCardActions.LoadSourceImageAsync`). `VnCardActions` holds the shared Get and
  wishlist logic. There is no Download button: the app never downloads a visual novel itself.
- **Store browser** (`VnStoreBrowser.xaml`, the home page): grid and list both use `VnCard`. Opening a details page
  saves the scroll offset (`VnStoreBrowserViewModel.SavedScrollOffset`); Back shows the same view model again, so
  search, filters, page and scroll position come back.
- **Tag filters** (the filters row): TAGS are picked tags, all of which must apply; EXCLUDE are tags none of which may
  apply, on any of the title's sites (`CatalogQuery.ExcludedTagNames`; VNDB spoiler tags don't count, as for picked
  tags). Both dropdowns share the `VnTagOption`s (`IsSelected` / `IsExcluded`); a tag is never both, so picking it
  un-excludes it and the other way round. Saved searches keep them as `SearchConfig.ExcludedTags` (part of the key
  only when there are any, so older saved searches keep theirs).
- **Details page** (`VnDetailsViewModel` + `View/Browser/VnDetailsPage.xaml`), pushed in the same tab with
  `RequestNavigate`: cover, title, developer, release, all tags (`CatalogRepo.GetAllTagsAsync`) and description;
  Sources (`VnLinks.AllAsync`, official first, each with an icon; F95zone only as a thread link); "Add to Wishlist" ⇄
  "On Wishlist ✓"; "In your library (…)" with Play (the local copy through `IVnLauncher`, else the installed Steam
  app); the user's rating and notes (notes save 600 ms after typing stops, and when the page closes); reviews; and
  "Similar visual novels".
- **Similar visual novels**: `IRecommendationService` (`Services/Library/Recommendations.cs`), local. Candidates
  share a tag or developer; the score is the Jaccard overlap of tag sets (VNDB tags first) plus 0.25 for the same
  developer and 0.1 for the same engine. The top 8 are fetched as cards with `CatalogRepo.GetCardsAsync`.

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

- **Collections list** (`View/Library/LibraryNav.xaml`): lives in the navigation sidebar, under the Library item, and
  slides down when that item is expanded (`View/Components/SlideDownPanel.cs`) and back up when collapsed. The page has no
  left nav of its own; it shows the row selected in the list. The list is bound to the window's `LibraryShellViewModel`
  (`NavigationSidebarViewModel.LibraryShell`). Clicking a row (no Ctrl/Shift, no drag) or pressing Enter shows the Library
  page and closes an unpinned menu; a click on a collection waits out the double-click time first, since double-click
  renames. A rename started from the page opens the menu with the list showing (`NavRevealRequested`).
  It is a flat, multi-select `ListBox` of collection rows plus entry rows for the expanded collections, with no scroll
  viewer of its own (the sidebar scrolls). Read Later comes first, then the rest by name. Each row has a count badge, and
  Steam links get a Steam glyph. Row view models are kept by id across rescans, so selection and expanded state survive
  changes made in Explorer.
- **Collections**: "+ New collection" and rename (F2, double-click, context menu) are inline, with validation errors
  shown under the box. Delete is offered only for an empty collection other than Read Later; otherwise the item is
  disabled and its tooltip says why.
- **Moving**: drag one or more entries onto a collection row (or onto any entry in it), or use the right-click "Move to" submenu.
  The selection can span collections. Failures appear in a non-blocking message bar.
- **Which visual novel is this?** Nothing records where a download came from yet, so a local VN's sidecar starts
  with no `sourceIds`, and its gallery page has nothing to look its cover, details and screenshots up by. The page then
  lists likely catalog titles (`CatalogRepo.FindTitleMatchesAsync`: VNDB, F95zone and Steam titles that the folder's
  normalized name contains or that contain it, closest length first) and a catalog search. They are suggestions:
  nothing is saved until the user picks one ("This is it"), which writes its VNDB, F95zone and Steam ids to the
  sidecar (`LibraryService.SetSourceIdsAsync`, keeping the itch.io link and unknown fields).
- **Main area**: a collection shows its entries; a visual novel shows Play, Show in Explorer, Choose program… (local)
  or Remove from collection (Steam link), and where it is and what it launches.
- **Steam section**: below the collections when Steam is available (see Steam). Its main-area pages list the apps, and
  an app shows Play (through Steam), Add to collection / Move to, Show in Explorer (the install folder), Store page,
  Remove from collection, and the "This is a visual novel" choice.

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
- **Match chip** (Phase 6, see "Matching downloads to titles"): under an archive's name, "Wishlist: …" or
  "Catalog: …" with Accept / Change / Clear, or "Link to a title…" when nothing matched.
- **History tab:** what was imported, when, where to, the engine and any match note, with Show in Library (`NavigateTo("Library")` +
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
- `ImportHistoryNotes (HistoryId, Note)`: the "Matched wishlist entry: …" note. It is a separate table because the
  schema has no `ALTER TABLE` migrations.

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
