CREATE TABLE rooms (
  id TEXT PRIMARY KEY,
  token_hash TEXT NOT NULL,
  ip_hash TEXT NOT NULL,
  payload TEXT NOT NULL,
  updated_at INTEGER NOT NULL,
  expires_at INTEGER NOT NULL
);
CREATE INDEX rooms_expiry ON rooms(expires_at);
CREATE INDEX rooms_owner ON rooms(ip_hash, expires_at);
