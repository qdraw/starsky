//! Platform-neutral logic of the Linux desktop shell (no GTK).
//! Mirrors the macOS and Windows services; see `mac/SPEC.md` section 6.

pub mod backend;
pub mod defaults;
pub mod download;
pub mod file_watcher;
pub mod http;
pub mod i18n;
pub mod logger;
pub mod navigation;
pub mod paths;
pub mod port;
pub mod remote_url;
pub mod route;
pub mod settings;
pub mod url;
