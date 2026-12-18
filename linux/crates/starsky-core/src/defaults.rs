//! First-run defaults. The user normally picks the photo folder in the web app and the backend
//! stores it in `appsettings.json`; this only makes sure there is a writable folder before that.
//! The backend's own default sits next to its binary, which is read-only inside Flatpak.

use crate::paths::ApplicationPaths;
use std::path::{Path, PathBuf};

/// The user's Pictures folder from `user-dirs.dirs`, or `~/Pictures`.
pub fn pictures_dir(home: &Path, user_dirs_file: Option<&str>) -> PathBuf {
    let from_file = user_dirs_file.and_then(|text| {
        let line = text.lines().map(str::trim).find(|l| l.starts_with("XDG_PICTURES_DIR="))?;
        let value = line.split_once('=')?.1.trim().trim_matches('"');
        let expanded = value.replace("$HOME", &home.to_string_lossy());
        Some(PathBuf::from(expanded)).filter(|p| p.is_absolute() && p != home)
    });
    from_file.unwrap_or_else(|| home.join("Pictures"))
}

/// Writes `appsettings.json` with a default `StorageFolder` unless the file already exists, so a
/// choice the user saved in the web app is never overwritten. Returns the folder when it seeded.
pub fn seed_storage_folder(paths: &ApplicationPaths, pictures: &Path) -> Result<Option<PathBuf>, String> {
    let file = paths.app_settings_file();
    if file.exists() {
        return Ok(None);
    }
    let folder = pictures.join("starsky");
    std::fs::create_dir_all(&folder).map_err(|e| format!("cannot create {}: {e}", folder.display()))?;
    if let Some(dir) = file.parent() {
        std::fs::create_dir_all(dir).map_err(|e| format!("cannot create {}: {e}", dir.display()))?;
    }
    let json = serde_json::json!({ "app": { "StorageFolder": folder.to_string_lossy() } });
    std::fs::write(&file, serde_json::to_string_pretty(&json).map_err(|e| e.to_string())?)
        .map_err(|e| format!("cannot write {}: {e}", file.display()))?;
    Ok(Some(folder))
}

#[cfg(test)]
mod tests {
    use super::*;

    fn temp(name: &str) -> PathBuf {
        let dir = std::env::temp_dir().join(format!("starsky-defaults-{}-{name}", std::process::id()));
        let _ = std::fs::remove_dir_all(&dir);
        dir
    }

    fn paths_in(dir: &Path) -> ApplicationPaths {
        let d = dir.to_string_lossy().into_owned();
        ApplicationPaths::from_env(move |k| (k == "HOME").then(|| d.clone()))
    }

    #[test]
    fn reads_pictures_dir_and_expands_home() {
        let file = "XDG_DESKTOP_DIR=\"$HOME/Desktop\"\nXDG_PICTURES_DIR=\"$HOME/Afbeeldingen\"\n";
        assert_eq!(pictures_dir(Path::new("/home/u"), Some(file)), PathBuf::from("/home/u/Afbeeldingen"));
    }

    #[test]
    fn falls_back_when_missing_or_pointing_at_home() {
        let home = Path::new("/home/u");
        assert_eq!(pictures_dir(home, None), PathBuf::from("/home/u/Pictures"));
        assert_eq!(pictures_dir(home, Some("XDG_DESKTOP_DIR=\"/x\"")), PathBuf::from("/home/u/Pictures"));
        // xdg-user-dirs uses $HOME to mean "not set up".
        assert_eq!(pictures_dir(home, Some("XDG_PICTURES_DIR=\"$HOME\"")), PathBuf::from("/home/u/Pictures"));
        assert_eq!(pictures_dir(home, Some("XDG_PICTURES_DIR=\"relative\"")), PathBuf::from("/home/u/Pictures"));
    }

    #[test]
    fn seeds_once_and_creates_the_folder() {
        let dir = temp("seed");
        let paths = paths_in(&dir);
        let folder = seed_storage_folder(&paths, &dir.join("Pictures")).unwrap().unwrap();
        assert_eq!(folder, dir.join("Pictures/starsky"));
        assert!(folder.is_dir());
        let json: serde_json::Value = serde_json::from_str(&std::fs::read_to_string(paths.app_settings_file()).unwrap()).unwrap();
        assert_eq!(json["app"]["StorageFolder"], folder.to_string_lossy().as_ref());
        assert_eq!(seed_storage_folder(&paths, &dir.join("Pictures")).unwrap(), None);
    }

    #[test]
    fn never_overwrites_a_saved_choice() {
        let dir = temp("keep");
        let paths = paths_in(&dir);
        std::fs::create_dir_all(&paths.config_dir).unwrap();
        std::fs::write(paths.app_settings_file(), "{\"app\":{\"StorageFolder\":\"/chosen\"}}").unwrap();
        assert_eq!(seed_storage_folder(&paths, &dir.join("Pictures")).unwrap(), None);
        assert!(std::fs::read_to_string(paths.app_settings_file()).unwrap().contains("/chosen"));
        assert!(!dir.join("Pictures").exists());
    }
}
