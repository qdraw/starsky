use gtk4::gio::prelude::*;
use gtk4::{gio, glib};
use starsky_core::file_watcher::{is_ignored, Debouncer};
use std::cell::RefCell;
use std::path::{Path, PathBuf};
use std::rc::Rc;
use std::time::{Duration, Instant};

/// Watches the temp folder (downloaded files) for edits made in an external editor.
/// `gio::FileMonitor` is not recursive, so every sub-folder gets its own monitor.
pub struct FileWatcher {
    monitors: RefCell<Vec<gio::FileMonitor>>,
    debouncer: RefCell<Debouncer>,
    timer_running: RefCell<bool>,
    on_changed: Box<dyn Fn(&Path)>,
}

impl FileWatcher {
    pub fn start(root: &Path, on_changed: impl Fn(&Path) + 'static) -> Rc<Self> {
        let _ = std::fs::create_dir_all(root);
        let watcher = Rc::new(Self {
            monitors: RefCell::default(),
            debouncer: RefCell::default(),
            timer_running: RefCell::new(false),
            on_changed: Box::new(on_changed),
        });
        watcher.watch_tree(root);
        watcher
    }

    fn watch_tree(self: &Rc<Self>, dir: &Path) {
        self.watch_dir(dir);
        if let Ok(entries) = std::fs::read_dir(dir) {
            for entry in entries.flatten().filter(|e| e.path().is_dir()) {
                self.watch_tree(&entry.path());
            }
        }
    }

    fn watch_dir(self: &Rc<Self>, dir: &Path) {
        let file = gio::File::for_path(dir);
        let Ok(monitor) = file.monitor_directory(gio::FileMonitorFlags::WATCH_MOVES, gio::Cancellable::NONE) else {
            return;
        };
        let weak = Rc::downgrade(self);
        monitor.connect_changed(move |_, file, other, event| {
            if let Some(watcher) = weak.upgrade() {
                watcher.handle(file.path(), other.and_then(|o| o.path()), event);
            }
        });
        self.monitors.borrow_mut().push(monitor);
    }

    fn handle(self: &Rc<Self>, path: Option<PathBuf>, other: Option<PathBuf>, event: gio::FileMonitorEvent) {
        use gio::FileMonitorEvent as E;
        let Some(path) = path else { return };
        match event {
            E::Created | E::MovedIn if path.is_dir() => self.watch_tree(&path),
            // The .tmp -> final rename is the initial download, not a user edit.
            E::Renamed if !is_ignored(&path) => {
                if let Some(new) = other {
                    self.record(&new);
                }
            }
            E::Changed | E::Created | E::ChangesDoneHint | E::MovedIn => self.record(&path),
            _ => {}
        }
    }

    fn record(self: &Rc<Self>, path: &Path) {
        self.debouncer.borrow_mut().record(path, Instant::now());
        if !self.timer_running.replace(true) {
            let weak = Rc::downgrade(self);
            glib::timeout_add_local(Duration::from_millis(100), move || {
                let Some(watcher) = weak.upgrade() else { return glib::ControlFlow::Break };
                let due = watcher.debouncer.borrow_mut().take_due(Instant::now());
                for path in due {
                    (watcher.on_changed)(&path);
                }
                if watcher.debouncer.borrow().is_idle() {
                    watcher.timer_running.replace(false);
                    return glib::ControlFlow::Break;
                }
                glib::ControlFlow::Continue
            });
        }
    }
}
