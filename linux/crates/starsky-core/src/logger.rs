use std::io::Write;
use std::path::PathBuf;
use std::sync::Mutex;

#[derive(Debug, Clone, Copy, PartialEq, Eq, PartialOrd, Ord)]
pub enum Level {
    Info,
    Warning,
    Error,
}

impl Level {
    fn name(self) -> &'static str {
        match self {
            Level::Info => "Information",
            Level::Warning => "Warning",
            Level::Error => "Error",
        }
    }
}

/// Appends `yyyy-MM-dd HH:mm:ss [Level] Category: Message` to `starsky-{date}.log`.
/// Write failures are ignored: logging must never take the app down.
pub struct DailyFileLogger {
    dir: PathBuf,
    lock: Mutex<()>,
}

impl DailyFileLogger {
    pub fn new(dir: PathBuf) -> Self {
        Self { dir, lock: Mutex::new(()) }
    }

    pub fn log(&self, level: Level, category: &str, message: &str) {
        self.write(level, category, message, now_utc());
    }

    fn write(&self, level: Level, category: &str, message: &str, (date, time): (String, String)) {
        let _guard = self.lock.lock().unwrap_or_else(std::sync::PoisonError::into_inner);
        let _ = std::fs::create_dir_all(&self.dir);
        let file = self.dir.join(format!("starsky-{date}.log"));
        if let Ok(mut f) = std::fs::OpenOptions::new().create(true).append(true).open(file) {
            let _ = writeln!(f, "{date} {time} [{}] {category}: {message}", level.name());
        }
    }
}

/// UTC date and time from the system clock (civil-from-days, H. Hinnant), avoiding a date crate.
fn now_utc() -> (String, String) {
    let secs = std::time::SystemTime::now()
        .duration_since(std::time::UNIX_EPOCH)
        .map(|d| d.as_secs() as i64)
        .unwrap_or(0);
    format_utc(secs)
}

fn format_utc(secs: i64) -> (String, String) {
    let days = secs.div_euclid(86_400);
    let rem = secs.rem_euclid(86_400);
    let z = days + 719_468;
    let era = z.div_euclid(146_097);
    let doe = z.rem_euclid(146_097);
    let yoe = (doe - doe / 1_460 + doe / 36_524 - doe / 146_096) / 365;
    let doy = doe - (365 * yoe + yoe / 4 - yoe / 100);
    let mp = (5 * doy + 2) / 153;
    let day = doy - (153 * mp + 2) / 5 + 1;
    let month = if mp < 10 { mp + 3 } else { mp - 9 };
    let year = yoe + era * 400 + i64::from(month <= 2);
    (
        format!("{year:04}-{month:02}-{day:02}"),
        format!("{:02}:{:02}:{:02}", rem / 3600, rem % 3600 / 60, rem % 60),
    )
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn formats_known_instants() {
        assert_eq!(format_utc(0), ("1970-01-01".into(), "00:00:00".into()));
        assert_eq!(format_utc(1_709_164_800 + 3661), ("2024-02-29".into(), "01:01:01".into()));
        assert_eq!(format_utc(1_798_761_599), ("2026-12-31".into(), "23:59:59".into()));
    }

    #[test]
    fn appends_lines_to_the_daily_file() {
        let dir = std::env::temp_dir().join(format!("starsky-log-{}", std::process::id()));
        let _ = std::fs::remove_dir_all(&dir);
        let logger = DailyFileLogger::new(dir.clone());
        logger.write(Level::Info, "Backend", "started", ("2026-12-18".into(), "10:00:00".into()));
        logger.write(Level::Error, "Backend", "failed", ("2026-12-18".into(), "10:00:01".into()));
        let text = std::fs::read_to_string(dir.join("starsky-2026-12-18.log")).unwrap();
        assert_eq!(
            text,
            "2026-12-18 10:00:00 [Information] Backend: started\n2026-12-18 10:00:01 [Error] Backend: failed\n"
        );
    }

    #[test]
    fn unwritable_directory_is_silent() {
        let logger = DailyFileLogger::new(PathBuf::from("/proc/starsky-cannot-exist"));
        logger.log(Level::Warning, "x", "y");
    }
}
