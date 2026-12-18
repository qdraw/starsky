use serde::{Deserialize, Deserializer, Serialize, Serializer};
use std::path::{Path, PathBuf};

/// Serialised as 0/1, like the other desktop apps, so a settings file is portable.
#[derive(Debug, Clone, Copy, PartialEq, Eq, Default)]
pub enum RuntimeMode {
    #[default]
    Local,
    Remote,
}

impl Serialize for RuntimeMode {
    fn serialize<S: Serializer>(&self, s: S) -> Result<S::Ok, S::Error> {
        s.serialize_u8(match self {
            RuntimeMode::Local => 0,
            RuntimeMode::Remote => 1,
        })
    }
}

impl<'de> Deserialize<'de> for RuntimeMode {
    fn deserialize<D: Deserializer<'de>>(d: D) -> Result<Self, D::Error> {
        // Unknown values fall back to Local rather than discarding the whole settings file.
        Ok(if u8::deserialize(d)? == 1 { RuntimeMode::Remote } else { RuntimeMode::Local })
    }
}

pub const DEFAULT_ROUTE: &str = "?f=/";

#[derive(Debug, Clone, PartialEq, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase", default)]
pub struct SavedWindowState {
    pub route: String,
    pub left: f64,
    pub top: f64,
    pub width: f64,
    pub height: f64,
    pub is_maximized: bool,
}

impl Default for SavedWindowState {
    fn default() -> Self {
        Self { route: DEFAULT_ROUTE.into(), left: 100.0, top: 100.0, width: 1200.0, height: 800.0, is_maximized: false }
    }
}

#[derive(Debug, Clone, PartialEq, Serialize, Deserialize)]
#[serde(rename_all = "PascalCase", default)]
pub struct DesktopSettings {
    pub mode: RuntimeMode,
    pub remote_base_url: String,
    pub update_check_enabled: bool,
    pub mount_watcher_enabled: bool,
    /// UI language code ("en", "nl"); empty follows the system locale.
    pub language: String,
    /// Photo root for Local mode; empty uses the backend's own default.
    pub storage_folder: String,
    pub windows: Vec<SavedWindowState>,
}

impl Default for DesktopSettings {
    fn default() -> Self {
        Self {
            mode: RuntimeMode::Local,
            remote_base_url: String::new(),
            update_check_enabled: true,
            mount_watcher_enabled: false,
            language: String::new(),
            storage_folder: String::new(),
            windows: Vec::new(),
        }
    }
}

/// Reads and writes `settings.json`. Both directions are best effort: a missing or corrupt file
/// gives defaults, and a failed write is reported to the caller but never fatal.
#[derive(Debug)]
pub struct SettingsService {
    path: PathBuf,
    pub current: DesktopSettings,
}

impl SettingsService {
    pub fn load(path: &Path) -> Self {
        let current = std::fs::read_to_string(path)
            .ok()
            .and_then(|json| serde_json::from_str(&json).ok())
            .unwrap_or_default();
        Self { path: path.to_path_buf(), current }
    }

    pub fn save(&self) -> Result<(), String> {
        if let Some(dir) = self.path.parent() {
            std::fs::create_dir_all(dir).map_err(|e| format!("cannot create {}: {e}", dir.display()))?;
        }
        let json = serde_json::to_string_pretty(&self.current).map_err(|e| e.to_string())?;
        // Write-then-rename so a crash cannot leave a half-written settings file behind.
        let tmp = self.path.with_extension("json.tmp");
        std::fs::write(&tmp, json).map_err(|e| format!("cannot write {}: {e}", tmp.display()))?;
        std::fs::rename(&tmp, &self.path).map_err(|e| format!("cannot replace {}: {e}", self.path.display()))
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    fn temp_file(name: &str) -> PathBuf {
        let dir = std::env::temp_dir().join(format!("starsky-settings-{}-{name}", std::process::id()));
        std::fs::create_dir_all(&dir).unwrap();
        dir.join("settings.json")
    }

    #[test]
    fn missing_file_gives_defaults() {
        let s = SettingsService::load(&temp_file("missing"));
        assert_eq!(s.current, DesktopSettings::default());
        assert!(s.current.update_check_enabled);
    }

    #[test]
    fn corrupt_file_gives_defaults() {
        let path = temp_file("corrupt");
        std::fs::write(&path, "{ not json").unwrap();
        assert_eq!(SettingsService::load(&path).current, DesktopSettings::default());
    }

    #[test]
    fn round_trips_and_uses_windows_schema() {
        let path = temp_file("roundtrip");
        let mut s = SettingsService::load(&path);
        s.current.mode = RuntimeMode::Remote;
        s.current.remote_base_url = "https://photos.example.com".into();
        s.current.windows.push(SavedWindowState { route: "/?f=/a".into(), ..Default::default() });
        s.save().unwrap();

        let json = std::fs::read_to_string(&path).unwrap();
        assert!(json.contains("\"Mode\": 1"), "{json}");
        assert!(json.contains("\"RemoteBaseUrl\""), "{json}");
        assert_eq!(SettingsService::load(&path).current, s.current);
    }

    #[test]
    fn reads_windows_settings_with_missing_and_unknown_fields() {
        let path = temp_file("windows");
        std::fs::write(&path, r#"{"Mode":1,"RemoteBaseUrl":"http://x","UpdatePreRelease":true,"Windows":[{"Route":"/a","Left":5}]}"#)
            .unwrap();
        let s = SettingsService::load(&path).current;
        assert_eq!(s.mode, RuntimeMode::Remote);
        assert!(s.update_check_enabled);
        assert_eq!(s.windows[0].route, "/a");
        assert_eq!(s.windows[0].left, 5.0);
        assert_eq!(s.windows[0].width, 1200.0);
    }
}
