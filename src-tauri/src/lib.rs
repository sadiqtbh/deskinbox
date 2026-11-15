use chrono::{DateTime, Datelike, Duration, Local, TimeZone, Utc};
use rusqlite::{params, Connection, Result as SqlResult};
use serde::{Deserialize, Serialize};
use std::path::Path;

#[derive(Debug, Clone, Serialize, Deserialize)]
#[serde(rename_all = "camelCase")]
pub struct InboxItem {
    pub id: String,
    #[serde(rename = "type")]
    pub item_type: String,
    pub title: String,
    pub content: String,
    pub url: String,
    pub tags: Vec<String>,
    pub starred: bool,
    pub archived: bool,
    pub trashed: bool,
    pub completed: bool,
    pub reminder: Option<String>,
    pub reminder_at: Option<String>,
    pub created_at: String,
    pub updated_at: String,
    pub metadata: serde_json::Value,
}

pub fn validate_http_url(url: &str) -> Result<String, String> {
    let trimmed = url.trim();
    if trimmed.is_empty() || trimmed.len() > 2048 {
        return Err("URL must be between 1 and 2048 characters".into());
    }
    if trimmed.starts_with("http://") || trimmed.starts_with("https://") {
        Ok(trimmed.to_string())
    } else {
        Err("Only http:// and https:// URLs are allowed".into())
    }
}

pub fn validate_existing_path(path: &str) -> Result<String, String> {
    let trimmed = path.trim();
    if trimmed.is_empty() || trimmed.len() > 1024 {
        return Err("Invalid file path length".into());
    }
    let p = Path::new(trimmed);
    if !p.exists() {
        return Err("Target file does not exist on disk".into());
    }
    Ok(trimmed.to_string())
}

pub fn compute_reminder_iso(preset: &str, now: DateTime<Local>) -> Option<(String, String)> {
    match preset {
        "later" => {
            let target = now + Duration::hours(3);
            Some((target.with_timezone(&Utc).to_rfc3339(), "Later Today".into()))
        }
        "tomorrow" => {
            let next_day = now.date_naive().succ_opt()?;
            let naive_dt = next_day.and_hms_opt(9, 0, 0)?;
            let local_dt = Local.from_local_datetime(&naive_dt).single()?;
            Some((local_dt.with_timezone(&Utc).to_rfc3339(), "Tomorrow 9:00 AM".into()))
        }
        "monday" => {
            let weekday = now.weekday().num_days_from_sunday(); // 0 = Sun, 1 = Mon
            let days_until_monday = if weekday == 0 { 1 } else { 8 - weekday };
            let target_date = now.date_naive() + Duration::days(days_until_monday as i64);
            let naive_dt = target_date.and_hms_opt(9, 0, 0)?;
            let local_dt = Local.from_local_datetime(&naive_dt).single()?;
            Some((local_dt.with_timezone(&Utc).to_rfc3339(), "Mon 9:00 AM".into()))
        }
        _ => None,
    }
}

pub fn init_db(conn: &Connection) -> SqlResult<()> {
    conn.execute_batch(
        "CREATE TABLE IF NOT EXISTS items (
            id TEXT PRIMARY KEY,
            type TEXT NOT NULL,
            title TEXT NOT NULL,
            content TEXT NOT NULL DEFAULT '',
            url TEXT NOT NULL DEFAULT '',
            tags TEXT NOT NULL DEFAULT '[]',
            starred INTEGER NOT NULL DEFAULT 0,
            archived INTEGER NOT NULL DEFAULT 0,
            trashed INTEGER NOT NULL DEFAULT 0,
            completed INTEGER NOT NULL DEFAULT 0,
            reminder TEXT,
            reminder_at TEXT,
            created_at TEXT NOT NULL,
            updated_at TEXT NOT NULL,
            metadata TEXT NOT NULL DEFAULT '{}'
        );
        CREATE VIRTUAL TABLE IF NOT EXISTS items_fts USING fts5(
            id UNINDEXED,
            title,
            content,
            url,
            tags
        );",
    )
}

pub fn upsert_item(conn: &Connection, item: &InboxItem) -> SqlResult<()> {
    let tags_json = serde_json::to_string(&item.tags).unwrap_or_else(|_| "[]".into());
    let meta_json = serde_json::to_string(&item.metadata).unwrap_or_else(|_| "{}".into());
    conn.execute(
        "INSERT INTO items (id, type, title, content, url, tags, starred, archived, trashed, completed, reminder, reminder_at, created_at, updated_at, metadata)
         VALUES (?1, ?2, ?3, ?4, ?5, ?6, ?7, ?8, ?9, ?10, ?11, ?12, ?13, ?14, ?15)
         ON CONFLICT(id) DO UPDATE SET
            type=excluded.type, title=excluded.title, content=excluded.content, url=excluded.url,
            tags=excluded.tags, starred=excluded.starred, archived=excluded.archived, trashed=excluded.trashed,
            completed=excluded.completed, reminder=excluded.reminder, reminder_at=excluded.reminder_at,
            updated_at=excluded.updated_at, metadata=excluded.metadata",
        params![
            item.id,
            item.item_type,
            &item.title[..item.title.len().min(300)],
            &item.content[..item.content.len().min(20000)],
            item.url,
            tags_json,
            item.starred as i32,
            item.archived as i32,
            item.trashed as i32,
            item.completed as i32,
            item.reminder,
            item.reminder_at,
            item.created_at,
            item.updated_at,
            meta_json
        ],
    )?;
    conn.execute("DELETE FROM items_fts WHERE id = ?1", params![item.id])?;
    conn.execute(
        "INSERT INTO items_fts (id, title, content, url, tags) VALUES (?1, ?2, ?3, ?4, ?5)",
        params![item.id, item.title, item.content, item.url, tags_json],
    )?;
    Ok(())
}

pub fn run() {
    // Entry point for Tauri runtime
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn test_validate_http_url_allows_only_http_https() {
        assert!(validate_http_url("https://www.deskinbox.online").is_ok());
        assert!(validate_http_url("http://sadiqtbh.dev").is_ok());
        assert!(validate_http_url("javascript:alert(1)").is_err());
        assert!(validate_http_url("file:///C:/Windows/System32/cmd.exe").is_err());
        assert!(validate_http_url("").is_err());
    }

    #[test]
    fn test_compute_reminder_later_tomorrow_monday() {
        let now = Local::now();
        let later = compute_reminder_iso("later", now).unwrap();
        assert_eq!(later.1, "Later Today");
        let tomorrow = compute_reminder_iso("tomorrow", now).unwrap();
        assert_eq!(tomorrow.1, "Tomorrow 9:00 AM");
        let monday = compute_reminder_iso("monday", now).unwrap();
        assert_eq!(monday.1, "Mon 9:00 AM");
        assert!(compute_reminder_iso("invalid", now).is_none());
    }

    #[test]
    fn test_sqlite_repository_upsert_and_fts() {
        let conn = Connection::open_in_memory().unwrap();
        init_db(&conn).unwrap();
        let item = InboxItem {
            id: "test-1".into(),
            item_type: "note".into(),
            title: "Rust SQLite FTS5 Test".into(),
            content: "Full text search works offline".into(),
            url: "".into(),
            tags: vec!["#dev".into()],
            starred: true,
            archived: false,
            trashed: false,
            completed: false,
            reminder: None,
            reminder_at: None,
            created_at: "2026-11-11T00:00:00Z".into(),
            updated_at: "2026-11-11T00:00:00Z".into(),
            metadata: serde_json::json!({"wordCount": 5}),
        };
        upsert_item(&conn, &item).unwrap();
        let count: i64 = conn
            .query_row("SELECT COUNT(*) FROM items_fts WHERE items_fts MATCH 'offline'", [], |r| r.get(0))
            .unwrap();
        assert_eq!(count, 1);
    }
}
