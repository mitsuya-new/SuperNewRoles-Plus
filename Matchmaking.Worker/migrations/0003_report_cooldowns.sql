CREATE TABLE report_cooldowns (
  key TEXT PRIMARY KEY,
  expires_at INTEGER NOT NULL
);
CREATE INDEX report_cooldowns_expiration ON report_cooldowns(expires_at);
