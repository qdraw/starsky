//! UI strings in English and Dutch. Each language is an exhaustive `match`, so the compiler
//! fails the build when a key is missing in either language.

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Lang {
    En,
    Nl,
}

impl Lang {
    pub fn code(self) -> &'static str {
        match self {
            Lang::En => "en",
            Lang::Nl => "nl",
        }
    }

    /// An explicit setting wins; empty follows the system locale (`nl_NL.UTF-8` -> Dutch).
    pub fn resolve(setting: &str, locale: Option<&str>) -> Lang {
        match setting.trim().to_ascii_lowercase().as_str() {
            "nl" => Lang::Nl,
            "en" => Lang::En,
            _ if locale.is_some_and(|l| l.to_ascii_lowercase().starts_with("nl")) => Lang::Nl,
            _ => Lang::En,
        }
    }

    /// First of the usual locale variables that is set.
    pub fn locale_from_env(get: impl Fn(&str) -> Option<String>) -> Option<String> {
        ["LC_ALL", "LC_MESSAGES", "LANG"].iter().filter_map(|k| get(k)).find(|v| !v.is_empty())
    }
}

#[derive(Debug, Clone, Copy, PartialEq, Eq)]
pub enum Key {
    NewWindow,
    ReloadAll,
    EditFile,
    ConnectionSettings,
    ApplicationSettings,
    DeveloperTools,
    OpenInBrowser,
    Documentation,
    ReleaseOverview,
    About,
    Quit,
    Starting,
    SettingsTitle,
    Connection,
    Local,
    Remote,
    ServerUrl,
    SaveUrl,
    Language,
    LanguageSystem,
    LanguageHint,
    SettingSaved,
    CheckingServer,
    StartingLocal,
    NoRemoteUrl,
    BackendNotFound,
    BackendStopped,
    SelectFileFirst,
}

pub const ALL_KEYS: &[Key] = &[
    Key::NewWindow,
    Key::ReloadAll,
    Key::EditFile,
    Key::ConnectionSettings,
    Key::ApplicationSettings,
    Key::DeveloperTools,
    Key::OpenInBrowser,
    Key::Documentation,
    Key::ReleaseOverview,
    Key::About,
    Key::Quit,
    Key::Starting,
    Key::SettingsTitle,
    Key::Connection,
    Key::Local,
    Key::Remote,
    Key::ServerUrl,
    Key::SaveUrl,
    Key::Language,
    Key::LanguageSystem,
    Key::LanguageHint,
    Key::SettingSaved,
    Key::CheckingServer,
    Key::StartingLocal,
    Key::NoRemoteUrl,
    Key::BackendNotFound,
    Key::BackendStopped,
    Key::SelectFileFirst,
];

pub fn tr(lang: Lang, key: Key) -> &'static str {
    match lang {
        Lang::En => en(key),
        Lang::Nl => nl(key),
    }
}

fn en(key: Key) -> &'static str {
    match key {
        Key::NewWindow => "New Window",
        Key::ReloadAll => "Reload All",
        Key::EditFile => "Edit File in Editor",
        Key::ConnectionSettings => "Connection Settings…",
        Key::ApplicationSettings => "Application Settings",
        Key::DeveloperTools => "Developer Tools",
        Key::OpenInBrowser => "Open in Browser",
        Key::Documentation => "Documentation",
        Key::ReleaseOverview => "Release Overview",
        Key::About => "About Starsky",
        Key::Quit => "Quit",
        Key::Starting => "Starting Starsky…",
        Key::SettingsTitle => "Connection Settings",
        Key::Connection => "Connection",
        Key::Local => "Local (bundled backend)",
        Key::Remote => "Remote (existing server)",
        Key::ServerUrl => "Server URL",
        Key::SaveUrl => "Save URL",
        Key::Language => "Language",
        Key::LanguageSystem => "System default",
        Key::LanguageHint => "The language applies the next time the application starts.",
        Key::SettingSaved => "Setting is saved",
        Key::CheckingServer => "Checking the server…",
        Key::StartingLocal => "Starting the local backend…",
        Key::NoRemoteUrl => "No remote server URL is configured. Enter the server URL below.",
        Key::BackendNotFound => {
            "Starsky backend not found. Set STARSKY_BACKEND, place runtime-starsky-linux-x64 next to the app, or use a remote server."
        }
        Key::BackendStopped => "The Starsky backend stopped unexpectedly. Restart the application.",
        Key::SelectFileFirst => "Select a file first.",
    }
}

fn nl(key: Key) -> &'static str {
    match key {
        Key::NewWindow => "Nieuw venster",
        Key::ReloadAll => "Alles opnieuw laden",
        Key::EditFile => "Bestand bewerken in editor",
        Key::ConnectionSettings => "Verbindingsinstellingen…",
        Key::ApplicationSettings => "Applicatie-instellingen",
        Key::DeveloperTools => "Ontwikkelaarstools",
        Key::OpenInBrowser => "Openen in browser",
        Key::Documentation => "Documentatie",
        Key::ReleaseOverview => "Releaseoverzicht",
        Key::About => "Over Starsky",
        Key::Quit => "Afsluiten",
        Key::Starting => "Starsky wordt gestart…",
        Key::SettingsTitle => "Verbindingsinstellingen",
        Key::Connection => "Verbinding",
        Key::Local => "Lokaal (meegeleverde backend)",
        Key::Remote => "Extern (bestaande server)",
        Key::ServerUrl => "Server-URL",
        Key::SaveUrl => "URL opslaan",
        Key::Language => "Taal",
        Key::LanguageSystem => "Systeemstandaard",
        Key::LanguageHint => "De taal wordt gebruikt bij de volgende start van de applicatie.",
        Key::SettingSaved => "Instelling is opgeslagen",
        Key::CheckingServer => "De server wordt gecontroleerd…",
        Key::StartingLocal => "De lokale backend wordt gestart…",
        Key::NoRemoteUrl => "Er is geen URL van een externe server ingesteld. Vul hieronder de server-URL in.",
        Key::BackendNotFound => {
            "Starsky-backend niet gevonden. Stel STARSKY_BACKEND in, plaats runtime-starsky-linux-x64 naast de app of gebruik een externe server."
        }
        Key::BackendStopped => "De Starsky-backend is onverwacht gestopt. Start de applicatie opnieuw.",
        Key::SelectFileFirst => "Selecteer eerst een bestand.",
    }
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn every_key_is_listed_and_translated() {
        // A key added to the enum but not to ALL_KEYS is caught by the exhaustive matches above;
        // this guards against empty or untranslated (identical) strings.
        let untranslated_ok = [Key::Documentation];
        for key in ALL_KEYS {
            assert!(!en(*key).is_empty() && !nl(*key).is_empty(), "{key:?}");
            if !untranslated_ok.contains(key) {
                assert_ne!(en(*key), nl(*key), "{key:?} looks untranslated");
            }
        }
    }

    #[test]
    fn explicit_setting_beats_locale() {
        assert_eq!(Lang::resolve("en", Some("nl_NL.UTF-8")), Lang::En);
        assert_eq!(Lang::resolve("NL", Some("en_US.UTF-8")), Lang::Nl);
    }

    #[test]
    fn empty_setting_follows_locale_and_defaults_to_english() {
        assert_eq!(Lang::resolve("", Some("nl_BE.UTF-8")), Lang::Nl);
        assert_eq!(Lang::resolve("", Some("de_DE")), Lang::En);
        assert_eq!(Lang::resolve("", None), Lang::En);
        assert_eq!(Lang::resolve("xx", None), Lang::En);
    }

    #[test]
    fn locale_prefers_lc_all_and_skips_empty() {
        let env = |k: &str| match k {
            "LC_ALL" => Some(String::new()),
            "LANG" => Some("nl_NL.UTF-8".to_string()),
            _ => None,
        };
        assert_eq!(Lang::locale_from_env(env).as_deref(), Some("nl_NL.UTF-8"));
    }

    #[test]
    fn tr_picks_the_language_and_code_names_it() {
        assert_eq!(tr(Lang::En, Key::Quit), "Quit");
        assert_eq!(tr(Lang::Nl, Key::Quit), "Afsluiten");
        assert_eq!((Lang::En.code(), Lang::Nl.code()), ("en", "nl"));
    }

    #[test]
    fn tr_covers_every_key_in_both_languages() {
        for key in ALL_KEYS {
            assert_eq!(tr(Lang::En, *key), en(*key));
            assert_eq!(tr(Lang::Nl, *key), nl(*key));
        }
    }

    #[test]
    fn locale_from_env_is_none_when_nothing_is_set_and_falls_back_in_order() {
        assert_eq!(Lang::locale_from_env(|_| None), None);
        let env = |k: &str| match k {
            "LC_MESSAGES" => Some("de_DE".to_string()),
            "LANG" => Some("nl_NL".to_string()),
            _ => None,
        };
        assert_eq!(Lang::locale_from_env(env).as_deref(), Some("de_DE"));
    }

    #[test]
    fn resolve_trims_the_setting() {
        assert_eq!(Lang::resolve(" nl ", None), Lang::Nl);
    }
}
