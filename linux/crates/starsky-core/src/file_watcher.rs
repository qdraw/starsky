use std::collections::HashMap;
use std::path::{Path, PathBuf};
use std::time::{Duration, Instant};

pub const DEBOUNCE: Duration = Duration::from_millis(500);

/// `.tmp` files are partial downloads written by `download`; they are not user edits.
pub fn is_ignored(path: &Path) -> bool {
    path.extension().is_some_and(|e| e.eq_ignore_ascii_case("tmp"))
}

/// Collapses rapid successive change events per path into one notification. Pure state, so the
/// GTK head only has to feed it `gio::FileMonitor` events and poll `take_due` from a timer.
#[derive(Default)]
pub struct Debouncer {
    pending: HashMap<PathBuf, Instant>,
}

impl Debouncer {
    pub fn record(&mut self, path: &Path, now: Instant) {
        if !is_ignored(path) {
            self.pending.insert(path.to_path_buf(), now + DEBOUNCE);
        }
    }

    /// Paths whose quiet period has passed. Directories are skipped: they report a change
    /// whenever a child is written.
    pub fn take_due(&mut self, now: Instant) -> Vec<PathBuf> {
        let due: Vec<PathBuf> = self.pending.iter().filter(|(_, at)| **at <= now).map(|(p, _)| p.clone()).collect();
        for p in &due {
            self.pending.remove(p);
        }
        due.into_iter().filter(|p| p.is_file()).collect()
    }

    pub fn is_idle(&self) -> bool {
        self.pending.is_empty()
    }

    pub fn clear(&mut self) {
        self.pending.clear();
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn ignores_tmp_files_case_insensitively() {
        assert!(is_ignored(Path::new("/t/a.jpg.tmp")));
        assert!(is_ignored(Path::new("/t/a.TMP")));
        assert!(!is_ignored(Path::new("/t/a.jpg")));
    }

    #[test]
    fn repeated_events_reset_the_timer_and_fire_once() {
        let file = std::env::temp_dir().join(format!("starsky-watch-{}.jpg", std::process::id()));
        std::fs::write(&file, "x").unwrap();
        let t0 = Instant::now();
        let mut d = Debouncer::default();

        d.record(&file, t0);
        d.record(&file, t0 + Duration::from_millis(400));
        assert!(d.take_due(t0 + Duration::from_millis(600)).is_empty());
        assert_eq!(d.take_due(t0 + Duration::from_millis(900)), vec![file.clone()]);
        assert!(d.is_idle());
        std::fs::remove_file(file).unwrap();
    }

    #[test]
    fn skips_tmp_and_directories_and_vanished_files() {
        let t0 = Instant::now();
        let mut d = Debouncer::default();
        d.record(Path::new("/x/a.tmp"), t0);
        assert!(d.is_idle());
        d.record(&std::env::temp_dir(), t0);
        d.record(Path::new("/does/not/exist.jpg"), t0);
        assert!(d.take_due(t0 + DEBOUNCE).is_empty());
        assert!(d.is_idle());
    }
}
