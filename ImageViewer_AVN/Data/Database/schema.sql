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
    AVNId                TEXT PRIMARY KEY, -- Guid
    DisplayTitle         TEXT    NOT NULL, -- user-editable
    OriginalTitle        TEXT    NOT NULL,
    SourceUrl            TEXT    NOT NULL,
    LibraryRootPath      TEXT    NOT NULL, -- ...\Library\{AVNId}\
    OriginalPath         TEXT    NOT NULL, -- ...\Library\{AVNId}\Original\file.cbz OR folder path
    CoverThumbnailPath   TEXT    NULL,     -- ...\Derived\Thumbnails\cover.webp
    ExtractedFilesPath   TEXT    NULL,
    PageCount            INTEGER NOT NULL DEFAULT 0,
    GameResolutionWidth  INTEGER NULL,
    GameResolutionHeight INTEGER NULL,
    AddedAtUtc           TEXT    NOT NULL, -- ISO-8601
    UpdatedAtUtc         TEXT    NOT Null,
    LastOpenedAtUtc      TEXT    NULL,
    IsFavorite           INTEGER NOT NULL DEFAULT 0
);

CREATE INDEX IF NOT EXISTS IX_AVNs_AddedAtUtc
    ON AVN (AddedAtUtc DESC);

CREATE INDEX IF NOT EXISTS IX_AVNs_DisplayTitle
    ON AVN (DisplayTitle);

-- ========== Pages ==========
CREATE TABLE IF NOT EXISTS Pages
(
    AVNId      TEXT    NOT NULL,
    PageIndex  INTEGER NOT NULL,
    SourceKind INTEGER NOT NULL, -- 1=ArchiveEntry, 2=FilePath, 3=PdfPage
    SourceRef  TEXT    NOT NULL, -- ArchiveEntryName OR AbsoluteFilePath OR "pdf:pageIndex"
    Width      INTEGER NULL,
    Height     INTEGER NULL,

    PRIMARY KEY (AVNId, PageIndex),
    FOREIGN KEY (AVNId) REFERENCES AVN (AVNId) ON DELETE CASCADE
);

CREATE INDEX IF NOT EXISTS IX_Pages_AVNId
    ON Pages (AVNId);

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
    IntentId             TEXT PRIMARY KEY, -- Guid
    AVNId                TEXT    NOT NULL,
    FileName             TEXT    NOT NULL,
    SourceUrl            TEXT    NOT NULL,
    FileType             INTEGER NOT NULL,
    Status               INTEGER NOT NULL,
    PagesReceived        INTEGER NOT NULL DEFAULT 0,
    TotalPages           INTEGER NOT NULL DEFAULT 0,
    TotalBytesReceived   INTEGER NOT NULL,
    CreatedAtUtc         TEXT    NOT NULL,
    UpdatedAtUtc         TEXT    NOT NULL,
    TargetOriginalFolder TEXT    NOT NULL, -- ...\Library\{AVNId}\Original\
    DownloadedFilePath   TEXT    NULL,     -- actual file path once known
    FailureReason        TEXT    NULL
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
