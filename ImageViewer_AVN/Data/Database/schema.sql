PRAGMA foreign_keys = ON;

-- ========== Schema Version ==========
CREATE TABLE IF NOT EXISTS SchemaVersion
(
    Version INTEGER NOT NULL
);

-- ========== User ==========
CREATE TABLE IF NOT EXISTS User
(
    UserId         TEXT PRIMARY KEY,
    IsLoggedInFlag INTEGER NOT NULL DEFAULT 0,
    UserName       TEXT,
    UserEmail      TEXT
);

-- ========== User Settings ==========
CREATE TABLE IF NOT EXISTS UserSettings
(
    UserSettingsId           TEXT PRIMARY KEY,
    UserId                   TEXT    NOT NULL,
    ShowImportToastOnLoad    INTEGER NOT NULL DEFAULT 1,
    DefaultDownloadDirectory TEXT    NOT NULL,
    FOREIGN KEY (UserId
        ) REFERENCES User (UserId) ON DELETE CASCADE
);

-- Settings added after UserSettings, one row per key (no ALTER TABLE needed for new settings). Keys are listed in
-- SettingsKeys.cs; values are strings (lists as JSON arrays).
CREATE TABLE IF NOT EXISTS UserSettingValues
(
    UserSettingsId TEXT NOT NULL,
    Key            TEXT NOT NULL,
    Value          TEXT NOT NULL,
    PRIMARY KEY (UserSettingsId, Key),
    FOREIGN KEY (UserSettingsId) REFERENCES UserSettings (UserSettingsId) ON DELETE CASCADE
);

-- ========== AVN ==========
CREATE TABLE IF NOT EXISTS AVN
(
    AVNId                TEXT PRIMARY KEY,
    DisplayTitle         TEXT    NOT NULL,
    OriginalTitle        TEXT    NOT NULL,
    SourceUrl            TEXT    NOT NULL,
    GameFolder           TEXT    NOT NULL,
    CoverThumbnailPath   TEXT    NULL,
    ExtractedFilesPath   TEXT    NULL,
    PageCount            INTEGER NOT NULL DEFAULT 0,
    GameResolutionWidth  INTEGER NULL,
    GameResolutionHeight INTEGER NULL,
    AddedAtUtc           TEXT    NOT NULL,
    UpdatedAtUtc         TEXT    NOT Null,
    LastOpenedAtUtc      TEXT    NULL,
    Playtime             INTEGER NOT NULL DEFAULT 0,
    IsFavorite           INTEGER NOT NULL DEFAULT 0
);

CREATE INDEX IF NOT EXISTS IX_AVNs_AddedAtUtc
    ON AVN (AddedAtUtc DESC);

CREATE INDEX IF NOT EXISTS IX_AVNs_DisplayTitle
    ON AVN (DisplayTitle);

-- ========== ExtractedAssets ==========
CREATE TABLE IF NOT EXISTS ExtractedAssets
(
    ExtractedAssetsId    TEXT PRIMARY KEY,
    GameFolder           TEXT    NOT NULL,
    CoverThumbnailPath   TEXT    NULL,
    ExtractedFilesPath   TEXT    NULL,
    CacheFolder          TEXT    NULL,
    PageCount            INTEGER NOT NULL DEFAULT 0,
    GameResolutionWidth  INTEGER NULL,
    GameResolutionHeight INTEGER NULL,
    AddedAtUtc           TEXT    NOT NULL,
    UpdatedAtUtc         TEXT    NOT Null,
    LastOpenedAtUtc      TEXT    NULL,
    Playtime             TEXT    NULL,
    IsFavorite           INTEGER NOT NULL DEFAULT 0
);

-- ========== Favorite Scenes ==========
-- One row per in-game save copied into the Image Viewer library.
CREATE TABLE IF NOT EXISTS FavoriteScenes
(
    FavoriteSceneId TEXT NOT NULL PRIMARY KEY, -- FavoriteScene.Id
    AVNId           TEXT NOT NULL,             -- FavoriteScene.GameId
    Slot            TEXT NOT NULL,             -- "1-3", "quick-1"
    Title           TEXT NULL,                 -- save name the player typed
    Label           TEXT NULL,                 -- script label when saved
    SaveFilePath    TEXT NOT NULL,             -- library copy of the .save
    ThumbnailPath   TEXT NULL,                 -- screenshot.png from the save
    SavedAtUtc      TEXT NOT NULL,             -- ISO 8601 ("o"), same as AVN.UpdatedAtUtc

    FOREIGN KEY (AVNId) REFERENCES AVN (AVNId) ON DELETE CASCADE
);

-- "Scenes for this game, newest first"
CREATE INDEX IF NOT EXISTS IX_FavoriteScenes_AVNId_SavedAtUtc
    ON FavoriteScenes (AVNId, SavedAtUtc DESC);

-- ========== Source links (URL strings only) ==========
CREATE TABLE IF NOT EXISTS SourceLinks
(
    AVNId      TEXT NOT NULL,
    SourceUrl  TEXT NOT NULL,
    AddedAtUtc TEXT NOT NULL,

    PRIMARY KEY (AVNId, SourceUrl),
    FOREIGN KEY (AVNId) REFERENCES AVN (AVNId) ON DELETE CASCADE
);

CREATE INDEX IF NOT EXISTS IX_SourceLinks_SourceUrl
    ON SourceLinks (SourceUrl);


-- ========== Reading state ==========
CREATE TABLE IF NOT EXISTS ReadingState
(
    AVNId         TEXT PRIMARY KEY,
    LastPageIndex INTEGER NOT NULL DEFAULT 0,
    LastReadAtUtc TEXT    NULL,
    FOREIGN KEY (AVNId) REFERENCES AVN (AVNId) ON DELETE CASCADE
);


-- ========== Import Intents ==========
CREATE TABLE IF NOT EXISTS ImportIntents
(
    IntentId           TEXT PRIMARY KEY, -- Guid
    AVNId              TEXT    NOT NULL,
    FileName           TEXT    NOT NULL,
    SourceUrl          TEXT    NOT NULL,
    FileType           INTEGER NOT NULL,
    Status             INTEGER NOT NULL,
    PagesReceived      INTEGER NOT NULL DEFAULT 0,
    TotalPages         INTEGER NOT NULL DEFAULT 0,
    TotalBytesReceived INTEGER NOT NULL DEFAULT 0,
    TotalBytes         INTEGER NOT NULL DEFAULT 0,
    CreatedAtUtc       TEXT    NOT NULL,
    UpdatedAtUtc       TEXT    NOT NULL,
    GameFolder         TEXT    NOT NULL,
    DownloadedFilePath TEXT    NULL,
    FailureReason      TEXT    NULL
);

-- ========== Download Intents ==========
CREATE TABLE IF NOT EXISTS DownloadIntents
(
    IntentId           TEXT PRIMARY KEY, -- Guid
    FileName           TEXT    NOT NULL,
    SourceUrl          TEXT    NOT NULL,
    FileType           INTEGER NOT NULL,
    Status             INTEGER NOT NULL,
    TotalBytesReceived INTEGER NOT NULL,
    CreatedAtUtc       TEXT    NOT NULL,
    UpdatedAtUtc       TEXT    NOT NULL,
    DownloadedFilePath TEXT    NULL,
    FailureReason      TEXT    NULL
);

CREATE INDEX IF NOT EXISTS IX_ImportIntents_Status
    ON ImportIntents (Status);

CREATE INDEX IF NOT EXISTS IX_ImportIntents_CreatedAtUtc
    ON ImportIntents (CreatedAtUtc DESC);

CREATE INDEX IF NOT EXISTS IX_ImportIntents_SourceUrl
    ON ImportIntents (SourceUrl);

-- ========== VNDB catalog (local mirror, filled by VndbSyncService) ==========
-- Data from vndb.org is under the Open Database License; credit VNDB wherever it is shown.
-- Images and descriptions are NOT covered by that license (see vndb.org/d17#4).
CREATE TABLE IF NOT EXISTS VndbVisualNovels
(
    VnId              TEXT PRIMARY KEY,           -- vndbid, e.g. "v17"
    NumericId         INTEGER NOT NULL UNIQUE,    -- 17; used for ordering and the id > cursor
    Title             TEXT    NOT NULL,
    AltTitle          TEXT    NULL,
    Description       TEXT    NULL,
    Released          TEXT    NULL,               -- "YYYY-MM-DD", "YYYY-MM", "YYYY" or "TBA"
    DevStatus         INTEGER NOT NULL DEFAULT 0, -- 0 finished, 1 in development, 2 cancelled
    OriginalLanguage  TEXT    NULL,
    Languages         TEXT    NOT NULL DEFAULT '[]', -- JSON array
    Platforms         TEXT    NOT NULL DEFAULT '[]', -- JSON array
    Developers        TEXT    NOT NULL DEFAULT '[]', -- JSON array of names
    ImageUrl          TEXT    NULL,
    ImageThumbnailUrl TEXT    NULL,
    ImageSexual       REAL    NULL,               -- 0..2 average flag vote
    ImageViolence     REAL    NULL,               -- 0..2
    Rating            REAL    NULL,               -- Bayesian 10..100
    VoteCount         INTEGER NOT NULL DEFAULT 0,
    LengthMinutes     INTEGER NULL,
    SyncedAtUtc       TEXT    NOT NULL
);

CREATE INDEX IF NOT EXISTS IX_VndbVisualNovels_Rating
    ON VndbVisualNovels (Rating DESC);

CREATE INDEX IF NOT EXISTS IX_VndbVisualNovels_Released
    ON VndbVisualNovels (Released DESC);

CREATE INDEX IF NOT EXISTS IX_VndbVisualNovels_SyncedAtUtc
    ON VndbVisualNovels (SyncedAtUtc);

CREATE TABLE IF NOT EXISTS VndbVnTags
(
    VnId    TEXT    NOT NULL REFERENCES VndbVisualNovels (VnId) ON DELETE CASCADE,
    TagId   TEXT    NOT NULL, -- e.g. "g32"
    Name    TEXT    NOT NULL,
    Rating  REAL    NOT NULL, -- 0 (exclusive) .. 3
    Spoiler INTEGER NOT NULL, -- 0 none, 1 minor, 2 major
    PRIMARY KEY (VnId, TagId)
);

CREATE INDEX IF NOT EXISTS IX_VndbVnTags_TagId
    ON VndbVnTags (TagId);

-- Key/value progress for the sync (cursor, last run times).
CREATE TABLE IF NOT EXISTS VndbSyncState
(
    Key   TEXT PRIMARY KEY,
    Value TEXT NOT NULL
);

-- Normalized title keys (title + alt title) used to match F95zone threads to VNDB entries.
CREATE TABLE IF NOT EXISTS VndbTitleKeys
(
    Key  TEXT NOT NULL,
    VnId TEXT NOT NULL REFERENCES VndbVisualNovels (VnId) ON DELETE CASCADE,
    PRIMARY KEY (Key, VnId)
);

CREATE INDEX IF NOT EXISTS IX_VndbTitleKeys_VnId
    ON VndbTitleKeys (VnId);

-- Stores a VN has a release on, from release external links (e.g. "steam", "itch", "dlsite").
CREATE TABLE IF NOT EXISTS VndbVnStores
(
    VnId  TEXT NOT NULL REFERENCES VndbVisualNovels (VnId) ON DELETE CASCADE,
    Store TEXT NOT NULL,
    PRIMARY KEY (VnId, Store)
);

CREATE INDEX IF NOT EXISTS IX_VndbVnStores_Store
    ON VndbVnStores (Store);

-- ========== F95zone catalog (local mirror, filled by F95SyncService) ==========
CREATE TABLE IF NOT EXISTS F95Games
(
    ThreadId    INTEGER PRIMARY KEY,
    Title       TEXT    NOT NULL,
    NormTitle   TEXT    NOT NULL, -- CatalogKeys.Normalize(Title)
    Creator     TEXT    NOT NULL DEFAULT '',
    NormCreator TEXT    NOT NULL DEFAULT '',
    Version     TEXT    NOT NULL DEFAULT '',
    Cover       TEXT    NULL,
    Rating      REAL    NOT NULL DEFAULT 0, -- 0..5, 0 = unrated
    Likes       INTEGER NOT NULL DEFAULT 0,
    Views       INTEGER NOT NULL DEFAULT 0,
    UpdatedTs   INTEGER NOT NULL DEFAULT 0, -- unix seconds of the last update
    VnId        TEXT    NULL,               -- matched VNDB entry (plain column: VNDB rows come and go)
    SyncedAtUtc TEXT    NOT NULL
);

CREATE INDEX IF NOT EXISTS IX_F95Games_VnId
    ON F95Games (VnId);

CREATE INDEX IF NOT EXISTS IX_F95Games_NormTitle
    ON F95Games (NormTitle);

-- Thread tags plus engine / status prefixes ("engine: ren'py", "status: completed"), lowercase.
CREATE TABLE IF NOT EXISTS F95GameTags
(
    ThreadId INTEGER NOT NULL REFERENCES F95Games (ThreadId) ON DELETE CASCADE,
    Name     TEXT    NOT NULL,
    PRIMARY KEY (ThreadId, Name)
);

CREATE INDEX IF NOT EXISTS IX_F95GameTags_Name
    ON F95GameTags (Name);

-- ========== Steam catalog (local mirror, filled by SteamSyncService) ==========
-- Games tagged "Visual Novel" in Steam's store search, plus Steam pages VNDB links to that the anonymous search
-- hides (adult-only games), read one by one from /api/appdetails.
CREATE TABLE IF NOT EXISTS SteamGames
(
    AppId         INTEGER PRIMARY KEY,
    Title         TEXT    NOT NULL,
    NormTitle     TEXT    NOT NULL,            -- CatalogKeys.Normalize(Title)
    Developer     TEXT    NOT NULL DEFAULT '', -- from app details only; search rows don't have it
    NormDeveloper TEXT    NOT NULL DEFAULT '',
    Description   TEXT    NULL,                -- app details only
    Image         TEXT    NULL,                -- search capsule (231x87) or app details header (460x215)
    Released      TEXT    NULL,                -- "YYYY-MM-DD", "YYYY-MM" or "YYYY", like VNDB
    ReviewPercent INTEGER NULL,                -- 0..100 positive; search rows only
    ReviewCount   INTEGER NOT NULL DEFAULT 0,
    ReviewSummary TEXT    NULL,                -- "Very Positive", …
    Price         TEXT    NULL,                -- "$9.99", "Free"
    FromSearch    INTEGER NOT NULL DEFAULT 1,  -- 1 seen in the tag search, 0 read from app details
    VnId          TEXT    NULL,                -- matched VNDB entry (plain column: VNDB rows come and go)
    SyncedAtUtc   TEXT    NOT NULL
);

CREATE INDEX IF NOT EXISTS IX_SteamGames_VnId
    ON SteamGames (VnId);

-- Steam user tags in vote order (Rank 0 = most voted). Names keep Steam's casing.
CREATE TABLE IF NOT EXISTS SteamGameTags
(
    AppId INTEGER NOT NULL REFERENCES SteamGames (AppId) ON DELETE CASCADE,
    Name  TEXT    NOT NULL,
    Rank  INTEGER NOT NULL,
    PRIMARY KEY (AppId, Name)
);

CREATE INDEX IF NOT EXISTS IX_SteamGameTags_Name
    ON SteamGameTags (Name COLLATE NOCASE);

-- Apps whose details Steam had none of (removed, or not a game), so they aren't asked for every run.
CREATE TABLE IF NOT EXISTS SteamAppMisses
(
    AppId        INTEGER PRIMARY KEY,
    CheckedAtUtc TEXT NOT NULL
);

-- Steam app ids from VNDB release links (filled by VndbSyncService). Used to match Steam games to VNDB entries
-- exactly. One app can list several VNs (bundles).
CREATE TABLE IF NOT EXISTS VndbSteamLinks
(
    VnId  TEXT    NOT NULL REFERENCES VndbVisualNovels (VnId) ON DELETE CASCADE,
    AppId INTEGER NOT NULL,
    PRIMARY KEY (VnId, AppId)
);

CREATE INDEX IF NOT EXISTS IX_VndbSteamLinks_AppId
    ON VndbSteamLinks (AppId);

-- ========== Saved searches and search history (Searches page) ==========

-- Home-page configurations the user saved, each with a title the user gave it. Saved searches are public: they're
-- published to other users when saved (once sharing is online). Config is SearchConfig JSON; ConfigKey is
-- SearchConfig.Key, so a configuration is saved once.
CREATE TABLE IF NOT EXISTS SavedSearches
(
    Id            INTEGER PRIMARY KEY,
    Name          TEXT    NOT NULL,
    ConfigKey     TEXT    NOT NULL UNIQUE,
    Config        TEXT    NOT NULL,
    CreatedUtc    TEXT    NOT NULL,
    LastOpenedUtc TEXT,
    OpenCount     INTEGER NOT NULL DEFAULT 0
);

-- Every home-page search with a non-default configuration (private; never shared).
CREATE TABLE IF NOT EXISTS SearchHistory
(
    Id          INTEGER PRIMARY KEY,
    ConfigKey   TEXT NOT NULL,
    Config      TEXT NOT NULL,
    SearchedUtc TEXT NOT NULL
);

CREATE INDEX IF NOT EXISTS IX_SearchHistory_SearchedUtc
    ON SearchHistory (SearchedUtc);

CREATE INDEX IF NOT EXISTS IX_SearchHistory_ConfigKey
    ON SearchHistory (ConfigKey);

-- ========== Import Manager (docs/ARCHITECTURE.md, "Import Manager") ==========

-- Files the Import Manager no longer lists: dismissed by the user, or already imported. Keyed by path, size and
-- modified time, so a new download to the same path (an update) is listed again.
CREATE TABLE IF NOT EXISTS ImportSeenFiles
(
    Path          TEXT    NOT NULL COLLATE NOCASE,
    Size          INTEGER NOT NULL,
    ModifiedTicks INTEGER NOT NULL,
    Reason        TEXT    NOT NULL, -- 'dismissed' or 'imported'
    SeenUtc       TEXT    NOT NULL,
    PRIMARY KEY (Path, Size, ModifiedTicks)
);

-- Visual novels imported through the Import Manager (the History tab).
CREATE TABLE IF NOT EXISTS ImportHistory
(
    Id              TEXT PRIMARY KEY, -- Guid
    VnKey           TEXT NULL,
    LibraryEntryId  TEXT NULL,        -- the entry's id (its sidecar id)
    Title           TEXT NOT NULL,
    SourcePath      TEXT NOT NULL,
    DestinationPath TEXT NULL,
    Engine          TEXT NULL,
    Outcome         INTEGER NOT NULL, -- ImportOutcome
    FailureReason   TEXT NULL,
    AtUtc           TEXT NOT NULL
);

CREATE INDEX IF NOT EXISTS IX_ImportHistory_AtUtc
    ON ImportHistory (AtUtc);

-- A note on an import, e.g. "Matched wishlist entry: Eternum" (a separate table so ImportHistory needs no new column).
CREATE TABLE IF NOT EXISTS ImportHistoryNotes
(
    HistoryId TEXT PRIMARY KEY REFERENCES ImportHistory (Id) ON DELETE CASCADE,
    Note      TEXT NOT NULL
);

-- ========== Steam library (SteamLibraryService) ==========

-- The user's choice for one installed Steam app: "This is a visual novel" (1) or unmarked although the catalog
-- matched it (0). No row: the catalog decides.
CREATE TABLE IF NOT EXISTS SteamVnOverrides
(
    AppId      INTEGER PRIMARY KEY,
    IsVn       INTEGER NOT NULL,
    UpdatedUtc TEXT    NOT NULL
);

-- Steam apps seen installed, with when they were first seen. "Automatically add newly installed Steam VNs" adds an
-- app once, when it's first seen after the setting was turned on.
CREATE TABLE IF NOT EXISTS SteamSeenApps
(
    AppId        INTEGER PRIMARY KEY,
    FirstSeenUtc TEXT    NOT NULL
);

-- ========== Visual novel details page (Phase 5) ==========
-- Local stores behind IWishlistService and IReviewService; a backend can replace them later. Keyed by VnKey.

-- The wishlist. Only the user adds or removes rows: never an import, a purchase, a Steam install or a sync.
CREATE TABLE IF NOT EXISTS Wishlist
(
    VnKey     TEXT PRIMARY KEY,
    Title     TEXT NOT NULL,
    CoverUrl  TEXT NULL,
    SourceIds TEXT NOT NULL DEFAULT '{}', -- VnSourceIds JSON
    AddedUtc  TEXT NOT NULL
);

-- The user's own rating (1..5, null = not rated) and private notes for a visual novel.
CREATE TABLE IF NOT EXISTS VnPersonal
(
    VnKey      TEXT PRIMARY KEY,
    Rating     INTEGER NULL,
    Notes      TEXT    NOT NULL DEFAULT '',
    UpdatedUtc TEXT    NOT NULL
);

-- Reviews shown on the details page. Until shared reviews exist, these are sample rows (IsSample = 1) with fake
-- user names, generated once per visual novel and kept so they stay the same.
CREATE TABLE IF NOT EXISTS VnReviews
(
    Id         TEXT PRIMARY KEY, -- Guid
    VnKey      TEXT    NOT NULL,
    Author     TEXT    NOT NULL,
    Rating     INTEGER NOT NULL, -- 1..5
    Text       TEXT    NOT NULL,
    IsSample   INTEGER NOT NULL DEFAULT 0,
    CreatedUtc TEXT    NOT NULL
);

CREATE INDEX IF NOT EXISTS IX_VnReviews_VnKey
    ON VnReviews (VnKey);
