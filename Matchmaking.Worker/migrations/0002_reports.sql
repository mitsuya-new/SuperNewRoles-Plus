CREATE TABLE report_threads (
  id TEXT PRIMARY KEY,
  owner TEXT NOT NULL,
  category TEXT NOT NULL,
  title TEXT NOT NULL,
  created_at TEXT NOT NULL,
  read_reply INTEGER NOT NULL DEFAULT 0
);
CREATE INDEX report_threads_owner ON report_threads(owner, created_at);
CREATE TABLE report_messages (
  id INTEGER PRIMARY KEY AUTOINCREMENT,
  thread_id TEXT NOT NULL REFERENCES report_threads(id) ON DELETE CASCADE,
  author TEXT NOT NULL CHECK (author IN ('player', 'support')),
  content TEXT NOT NULL,
  created_at TEXT NOT NULL
);
CREATE INDEX report_messages_thread ON report_messages(thread_id, id);
