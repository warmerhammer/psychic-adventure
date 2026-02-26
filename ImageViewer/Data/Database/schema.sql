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

-- ========== User Preferences ==========
CREATE TABLE IF NOT EXISTS UserPreferences
(
    UserPreferencesId     TEXT PRIMARY KEY,
    UserId                TEXT    NOT NULL,
    ShowImportToastOnLoad INTEGER NOT NULL DEFAULT 1,
    FOREIGN KEY (UserId) REFERENCES User (UserId) ON DELETE CASCADE
);

-- ========== Comics ==========
CREATE TABLE IF NOT EXISTS Comics
(
    ComicId            TEXT PRIMARY KEY, -- Guid
    DisplayTitle       TEXT    NOT NULL, -- user-editable
    OriginalTitle      TEXT    NOT NULL,
    SourceUrl          TEXT    NOT NULL,
    LibraryRootPath    TEXT    NOT NULL, -- ...\Library\{ComicId}\
    OriginalPath       TEXT    NOT NULL, -- ...\Library\{ComicId}\Original\file.cbz OR folder path
    CoverThumbnailPath TEXT    NULL,     -- ...\Derived\Thumbnails\cover.webp
    PageCount          INTEGER NOT NULL DEFAULT 0,
    FirstPageWidth     INTEGER NULL,
    FirstPageHeight    INTEGER NULL,
    AddedAtUtc         TEXT    NOT NULL, -- ISO-8601
    UpdatedAtUtc       TEXT    NOT Null,
    LastOpenedAtUtc    TEXT    NULL,
    IsFavorite         INTEGER NOT NULL DEFAULT 0
);

CREATE INDEX IF NOT EXISTS IX_Comics_AddedAtUtc
    ON Comics (AddedAtUtc DESC);

CREATE INDEX IF NOT EXISTS IX_Comics_DisplayTitle
    ON Comics (DisplayTitle);

-- ========== Pages ==========
CREATE TABLE IF NOT EXISTS Pages
(
    ComicId    TEXT    NOT NULL,
    PageIndex  INTEGER NOT NULL, -- 0-based
    SourceKind INTEGER NOT NULL, -- 1=ArchiveEntry, 2=FilePath, 3=PdfPage
    SourceRef  TEXT    NOT NULL, -- ArchiveEntryName OR AbsoluteFilePath OR "pdf:pageIndex"
    Width      INTEGER NULL,
    Height     INTEGER NULL,

    PRIMARY KEY (ComicId, PageIndex),
    FOREIGN KEY (ComicId) REFERENCES Comics (ComicId) ON DELETE CASCADE
);

CREATE INDEX IF NOT EXISTS IX_Pages_ComicId
    ON Pages (ComicId);

-- ========== Source links (URL strings only) ==========
CREATE TABLE IF NOT EXISTS SourceLinks
(
    ComicId    TEXT NOT NULL,
    SourceUrl  TEXT NOT NULL,
    AddedAtUtc TEXT NOT NULL,

    PRIMARY KEY (ComicId, SourceUrl),
    FOREIGN KEY (ComicId) REFERENCES Comics (ComicId) ON DELETE CASCADE
);

CREATE INDEX IF NOT EXISTS IX_SourceLinks_SourceUrl
    ON SourceLinks (SourceUrl);


-- ========== Reading state ==========
CREATE TABLE IF NOT EXISTS ReadingState
(
    ComicId       TEXT PRIMARY KEY,
    LastPageIndex INTEGER NOT NULL DEFAULT 0,
    LastReadAtUtc TEXT    NULL,
    FOREIGN KEY (ComicId) REFERENCES Comics (ComicId) ON DELETE CASCADE
);


-- ========== Import intents ==========
CREATE TABLE IF NOT EXISTS ImportIntents
(
    IntentId             TEXT PRIMARY KEY, -- Guid
    ComicId              TEXT    NOT NULL, -- reserved at download start
    FileName             TEXT    NOT NULL,
    SourceUrl            TEXT    NOT NULL,
    FileType             INTEGER NOT NULL,
    Status               INTEGER NOT NULL, -- 1=PendingDownload,2=DownloadCompleted,3=Importing,4=Imported,5=Cancelled,6=Failed,7=Rejected
    BytesReceived        INTEGER NOT NULL,
    TotalBytesToReceive  INTEGER NOT NULL,
    CreatedAtUtc         TEXT    NOT NULL,
    UpdatedAtUtc         TEXT    NOT NULL,
    TargetOriginalFolder TEXT    NOT NULL, -- ...\Library\{ComicId}\Original\
    DownloadedFilePath   TEXT    NULL,     -- actual file path once known
    FailureReason        TEXT    NULL
);

CREATE INDEX IF NOT EXISTS IX_ImportIntents_Status
    ON ImportIntents (Status);

CREATE INDEX IF NOT EXISTS IX_ImportIntents_CreatedAtUtc
    ON ImportIntents (CreatedAtUtc DESC);

CREATE INDEX IF NOT EXISTS IX_ImportIntents_SourceUrl
    ON ImportIntents (SourceUrl);
