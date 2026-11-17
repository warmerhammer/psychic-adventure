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
