use std::path::PathBuf;

/// XDG-based locations. Inside Flatpak the XDG variables already point into
/// `~/.var/app/<app-id>/`, so no special casing is needed.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct ApplicationPaths {
    pub config_dir: PathBuf,
    pub data_dir: PathBuf,
}

impl ApplicationPaths {
    pub fn from_env(get: impl Fn(&str) -> Option<String>) -> Self {
        let home = get("HOME").map(PathBuf::from).unwrap_or_else(|| PathBuf::from("."));
        let base = |var: &str, fallback: &str| {
            get(var)
                .filter(|v| !v.is_empty())
                .map(PathBuf::from)
                .unwrap_or_else(|| home.join(fallback))
        };
        Self {
            config_dir: base("XDG_CONFIG_HOME", ".config").join("starsky"),
            data_dir: base("XDG_DATA_HOME", ".local/share").join("starsky"),
        }
    }

    pub fn system() -> Self {
        Self::from_env(|k| std::env::var(k).ok())
    }

    pub fn app_settings_file(&self) -> PathBuf {
        self.config_dir.join("appsettings.json")
    }

    pub fn app_settings_local_file(&self) -> PathBuf {
        self.config_dir.join("appsettings.patch.json")
    }

    pub fn database_file(&self) -> PathBuf {
        self.data_dir.join("starsky.db")
    }

    pub fn temp_folder(&self) -> PathBuf {
        self.data_dir.join("temp")
    }

    pub fn thumbnail_temp_folder(&self) -> PathBuf {
        self.data_dir.join("thumbnailTemp")
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn uses_xdg_variables_when_set() {
        let p = ApplicationPaths::from_env(|k| match k {
            "XDG_CONFIG_HOME" => Some("/cfg".into()),
            "XDG_DATA_HOME" => Some("/data".into()),
            _ => None,
        });
        assert_eq!(p.config_dir, PathBuf::from("/cfg/starsky"));
        assert_eq!(p.database_file(), PathBuf::from("/data/starsky/starsky.db"));
    }

    #[test]
    fn falls_back_to_home() {
        let p = ApplicationPaths::from_env(|k| (k == "HOME").then(|| "/home/u".to_string()));
        assert_eq!(p.config_dir, PathBuf::from("/home/u/.config/starsky"));
        assert_eq!(p.data_dir, PathBuf::from("/home/u/.local/share/starsky"));
    }

    #[test]
    fn empty_xdg_variable_counts_as_unset() {
        let p = ApplicationPaths::from_env(|k| match k {
            "HOME" => Some("/home/u".into()),
            "XDG_DATA_HOME" => Some(String::new()),
            _ => None,
        });
        assert_eq!(p.data_dir, PathBuf::from("/home/u/.local/share/starsky"));
    }
}
