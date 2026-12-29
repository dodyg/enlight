PRAGMA user_version=1;
CREATE TABLE project (
    singleton INTEGER PRIMARY KEY CHECK (singleton=1),
    id TEXT NOT NULL,
    revision INTEGER NOT NULL CHECK (revision >= 0),
    content BLOB NOT NULL,
    updated_utc TEXT NOT NULL
) STRICT;
CREATE TABLE journal (
    revision INTEGER PRIMARY KEY CHECK (revision > 0),
    entry BLOB NOT NULL
) STRICT;
CREATE TABLE checkpoint (
    kind TEXT PRIMARY KEY CHECK (kind IN ('baseline','manual')),
    revision INTEGER NOT NULL,
    content BLOB NOT NULL
) STRICT;
