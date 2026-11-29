-- Additive SQLite upgrade for installations using the pre-authentication schema.
-- Back up the database first. The API also applies this upgrade on startup.
CREATE TABLE IF NOT EXISTS staff_logins (
    StaffMemberId TEXT NOT NULL PRIMARY KEY,
    Username TEXT NOT NULL,
    NormalizedUsername TEXT NOT NULL,
    PasswordHash TEXT NOT NULL,
    Role INTEGER NOT NULL,
    SessionStamp TEXT NOT NULL,
    FOREIGN KEY (StaffMemberId) REFERENCES staff_members(Id) ON DELETE CASCADE
);
CREATE UNIQUE INDEX IF NOT EXISTS IX_staff_logins_NormalizedUsername ON staff_logins (NormalizedUsername);
CREATE TABLE IF NOT EXISTS audit_log_entries (
    Id TEXT NOT NULL PRIMARY KEY,
    ActorStaffId TEXT NULL,
    Action TEXT NOT NULL,
    EntityType TEXT NOT NULL,
    EntityId TEXT NOT NULL,
    ChangedFields TEXT NOT NULL,
    OccurredAtUtc TEXT NOT NULL
);
CREATE INDEX IF NOT EXISTS IX_audit_log_entries_OccurredAtUtc ON audit_log_entries (OccurredAtUtc);
