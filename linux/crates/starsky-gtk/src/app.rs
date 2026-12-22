//! Application state and window management; mirrors `AppDelegate`, `WindowManager` and
//! `MainWindowController` of the macOS app (see `mac/SPEC.md` sections 4-6).

use crate::http::SoupHttpClient;
use crate::settings_dialog;
use crate::watcher::FileWatcher;
use gtk4 as gtk;
use gtk4::prelude::*;
use gtk4::{gio, glib};
use libadwaita as adw;
use starsky_core::backend::{find_backend_exe, Backend};
use starsky_core::defaults;
use starsky_core::download;
use starsky_core::i18n::{tr, Key, Lang};
use starsky_core::logger::{DailyFileLogger, Level};
use starsky_core::navigation::{self, Decision};
use starsky_core::paths::ApplicationPaths;
use starsky_core::route::RoutePersistence;
use starsky_core::settings::{RuntimeMode, SavedWindowState, SettingsService};
use starsky_core::url::Url;
use std::cell::{Cell, RefCell};
use std::path::PathBuf;
use std::rc::Rc;
use std::time::Duration;
use webkit6::prelude::*;
use webkit6::{LoadEvent, PolicyDecisionType};

pub const APP_VERSION: &str = env!("CARGO_PKG_VERSION");
const BACKEND_RESTART_DELAY: Duration = Duration::from_secs(2);

#[derive(Clone)]
pub struct MainWindow {
    pub window: adw::ApplicationWindow,
    pub webview: webkit6::WebView,
}

pub struct App {
    pub adw: adw::Application,
    pub paths: ApplicationPaths,
    pub lang: Lang,
    pub settings: RefCell<SettingsService>,
    logger: DailyFileLogger,
    backend: RefCell<Option<Backend>>,
    local_port: Cell<Option<u16>>,
    windows: RefCell<Vec<MainWindow>>,
    watcher: RefCell<Option<Rc<FileWatcher>>>,
    backend_restarted: Cell<bool>,
    shutting_down: Cell<bool>,
}

impl App {
    pub fn new(adw: adw::Application) -> Rc<Self> {
        let paths = ApplicationPaths::system();
        let settings = SettingsService::load(&paths.settings_file());
        let locale = Lang::locale_from_env(|k| std::env::var(k).ok());
        Rc::new(Self {
            adw,
            lang: Lang::resolve(&settings.current.language, locale.as_deref()),
            settings: RefCell::new(settings),
            logger: DailyFileLogger::new(paths.logs_dir()),
            paths,
            backend: RefCell::default(),
            local_port: Cell::default(),
            windows: RefCell::default(),
            watcher: RefCell::default(),
            backend_restarted: Cell::default(),
            shutting_down: Cell::default(),
        })
    }

    pub fn t(&self, key: Key) -> &'static str {
        tr(self.lang, key)
    }

    pub fn log(&self, level: Level, message: &str) {
        self.logger.log(level, "App", message);
    }

    // ---- startup and shutdown ------------------------------------------------------------

    pub fn activate(self: &Rc<Self>) {
        // Single instance: a second launch only brings the existing window forward.
        if let Some(window) = self.adw.active_window() {
            window.present();
            return;
        }
        self.start_file_watcher();
        let splash = self.show_splash();
        let app = self.clone();
        glib::spawn_future_local(async move {
            let result = app.prepare().await;
            match result {
                Ok(()) => app.restore_windows(),
                Err(message) => {
                    app.log(Level::Error, &message);
                    settings_dialog::open(&app, None, Some(&message));
                }
            }
            splash.close();
        });
    }

    pub fn shutdown(&self) {
        self.shutting_down.set(true);
        // Backend::drop stops the child process.
        self.backend.borrow_mut().take();
    }

    async fn prepare(self: &Rc<Self>) -> Result<(), String> {
        let settings = self.settings.borrow().current.clone();
        match settings.mode {
            RuntimeMode::Remote if settings.remote_base_url.trim().is_empty() => {
                Err(self.t(Key::NoRemoteUrl).into())
            }
            RuntimeMode::Remote => Ok(()),
            RuntimeMode::Local => self.ensure_backend().await,
        }
    }

    fn show_splash(self: &Rc<Self>) -> gtk::Window {
        let label = gtk::Label::builder().label(self.t(Key::Starting)).css_classes(["splash-label"]).build();
        let splash = gtk::Window::builder()
            .application(&self.adw)
            .default_width(320)
            .default_height(180)
            .resizable(false)
            .decorated(false)
            .css_classes(["splash"])
            .child(&label)
            .build();
        let css = gtk::CssProvider::new();
        #[allow(deprecated)]
        css.load_from_data(".splash { background: #1a1a2e; } .splash-label { color: white; }");
        if let Some(display) = gtk::gdk::Display::default() {
            gtk::style_context_add_provider_for_display(&display, &css, gtk::STYLE_PROVIDER_PRIORITY_APPLICATION);
        }
        splash.present();
        splash
    }

    // ---- backend lifecycle ---------------------------------------------------------------

    /// Starts the Local-mode backend unless it already runs.
    pub async fn ensure_backend(self: &Rc<Self>) -> Result<(), String> {
        if self.backend.borrow().is_some() {
            return Ok(());
        }
        // Spawn on the main thread: the kernel's parent-death signal is tied to the spawning
        // thread, and pool threads exit when idle.
        let spawned = self.spawn_backend(None)?;
        let healthy = gio::spawn_blocking(move || spawned.wait_until_healthy())
            .await
            .map_err(|_| "the startup thread panicked".to_string())??;
        self.local_port.set(Some(healthy.port()));
        self.log(Level::Info, &format!("Backend healthy on port {}", healthy.port()));
        *self.backend.borrow_mut() = Some(healthy);
        self.monitor_backend();
        Ok(())
    }

    fn spawn_backend(&self, port: Option<u16>) -> Result<Backend, String> {
        let exe_dir = std::env::current_exe().ok().and_then(|p| p.parent().map(std::path::Path::to_path_buf)).unwrap_or_default();
        let exe = find_backend_exe(std::env::var("STARSKY_BACKEND").ok().as_deref(), &exe_dir)
            .ok_or_else(|| self.t(Key::BackendNotFound).to_string())?;
        // Developer override only. Normally the user sets the folder in the web app and the
        // backend stores it; an environment variable would take precedence over that choice.
        let storage = std::env::var("STARSKY_STORAGE_FOLDER").ok();
        let storage = storage.as_deref().filter(|s| !s.is_empty());
        self.seed_default_storage_folder();
        match port {
            Some(port) => Backend::spawn_on_port(&exe, &self.paths, storage, port),
            None => Backend::spawn(&exe, &self.paths, storage),
        }
    }

    // Needs a writable folder on first run (the backend's own default is read-only in Flatpak).
    fn seed_default_storage_folder(&self) {
        let home = std::env::var("HOME").map(PathBuf::from).unwrap_or_default();
        // Inside Flatpak the real config dir is not XDG_CONFIG_HOME; HOME/.config is still readable.
        let user_dirs = std::fs::read_to_string(home.join(".config/user-dirs.dirs")).ok();
        let pictures = defaults::pictures_dir(&home, user_dirs.as_deref());
        match defaults::seed_storage_folder(&self.paths, &pictures) {
            Ok(Some(folder)) => self.log(Level::Info, &format!("Default photo folder: {}", folder.display())),
            Ok(None) => {}
            Err(e) => self.log(Level::Warning, &format!("Could not create the default photo folder: {e}")),
        }
    }

    /// Restarts a crashed backend once on the same port; a second crash is reported.
    fn monitor_backend(self: &Rc<Self>) {
        let app = self.clone();
        glib::timeout_add_seconds_local(2, move || {
            if app.shutting_down.get() {
                return glib::ControlFlow::Break;
            }
            let exited = app.backend.borrow_mut().as_mut().map(|b| b.has_exited());
            match exited {
                // The backend was stopped on purpose, or is healthy.
                None => glib::ControlFlow::Break,
                Some(false) => glib::ControlFlow::Continue,
                Some(true) => {
                    app.handle_backend_exit();
                    glib::ControlFlow::Break
                }
            }
        });
    }

    fn handle_backend_exit(self: &Rc<Self>) {
        let port = self.local_port.get();
        self.backend.borrow_mut().take();
        let app = self.clone();
        if self.backend_restarted.replace(true) || port.is_none() {
            self.log(Level::Error, "Backend stopped again after a restart");
            self.show_error(self.t(Key::BackendStopped));
            return;
        }
        self.log(Level::Warning, "Backend stopped unexpectedly, restarting once");
        glib::spawn_future_local(async move {
            glib::timeout_future(BACKEND_RESTART_DELAY).await;
            let restarted = match app.spawn_backend(port) {
                Ok(spawned) => gio::spawn_blocking(move || spawned.wait_until_healthy())
                    .await
                    .map_err(|_| "the restart thread panicked".to_string())
                    .and_then(|r| r),
                Err(e) => Err(e),
            };
            match restarted {
                Ok(backend) => {
                    *app.backend.borrow_mut() = Some(backend);
                    app.monitor_backend();
                    app.reload_all();
                }
                Err(message) => {
                    app.log(Level::Error, &message);
                    app.show_error(&format!("Could not restart the backend: {message}"));
                }
            }
        });
    }

    // ---- settings-driven actions ---------------------------------------------------------

    pub fn base_url(&self) -> String {
        let s = self.settings.borrow();
        navigation::effective_base_url(s.current.mode, &s.current.remote_base_url, self.local_port.get())
    }

    pub fn save_settings(&self) {
        if let Err(e) = self.settings.borrow().save() {
            self.log(Level::Warning, &format!("Could not save settings: {e}"));
        }
    }

    pub fn show_error(&self, message: &str) {
        let parent = self.adw.active_window();
        gtk::AlertDialog::builder().message("Starsky").detail(message).build().show(parent.as_ref());
    }

    // ---- windows -------------------------------------------------------------------------

    pub fn restore_windows(self: &Rc<Self>) {
        let saved = self.settings.borrow().current.windows.clone();
        if saved.is_empty() {
            self.open_main_window(None, None);
        }
        for state in &saved {
            self.open_main_window(Some(&state.route), Some(state));
        }
    }

    pub fn open_main_window(self: &Rc<Self>, route: Option<&str>, geometry: Option<&SavedWindowState>) {
        let default = SavedWindowState::default();
        let g = geometry.unwrap_or(&default);

        let webview = webkit6::WebView::new();
        if let Some(settings) = WebViewExt::settings(&webview) {
            settings.set_user_agent_with_application_details(Some("starsky"), Some(APP_VERSION));
        }
        let toolbar = adw::ToolbarView::new();
        let header = adw::HeaderBar::new();
        header.pack_end(&gtk::MenuButton::builder().icon_name("open-menu-symbolic").primary(true).menu_model(&crate::primary_menu(self.lang)).build());
        toolbar.add_top_bar(&header);
        toolbar.set_content(Some(&webview));
        let window = adw::ApplicationWindow::builder()
            .application(&self.adw)
            .title("Starsky")
            .default_width(g.width as i32)
            .default_height(g.height as i32)
            .content(&toolbar)
            .build();
        if g.is_maximized {
            window.maximize();
        }
        let main = MainWindow { window: window.clone(), webview: webview.clone() };

        let app = self.clone();
        webview.connect_decide_policy(move |_, decision, kind| app.decide_policy(decision, kind));
        let (app, mw) = (self.clone(), main.clone());
        webview.connect_load_changed(move |view, event| {
            if event == LoadEvent::Finished {
                if let Some(uri) = view.uri() {
                    app.persist_route(&mw, &uri);
                }
            }
        });
        let (app, mw) = (self.clone(), main.clone());
        window.connect_close_request(move |_| {
            app.on_window_closed(&mw);
            glib::Propagation::Proceed
        });

        self.windows.borrow_mut().push(main);
        webview.load_uri(&navigation::build_start_url(&self.base_url(), route));
        window.present();
    }

    pub fn reload_all(&self) {
        for w in self.windows.borrow().iter() {
            w.webview.reload();
        }
    }

    /// Drops the saved routes and starts over with one default window. The new window opens
    /// before the old ones close, otherwise the app would quit in between.
    pub fn reopen_all(self: &Rc<Self>) {
        let old: Vec<MainWindow> = self.windows.borrow_mut().drain(..).collect();
        let _ = RoutePersistence::new(&mut self.settings.borrow_mut()).clear_all();
        self.open_main_window(None, None);
        for w in old {
            w.window.destroy();
        }
    }

    pub async fn switch_to_local(self: &Rc<Self>) -> Result<(), String> {
        self.ensure_backend().await?;
        self.reopen_all();
        Ok(())
    }

    pub fn active_window(&self) -> Option<MainWindow> {
        let active = self.adw.active_window()?;
        self.windows.borrow().iter().find(|w| w.window.upcast_ref::<gtk::Window>() == &active).cloned()
    }

    fn index_of(&self, target: &MainWindow) -> Option<usize> {
        self.windows.borrow().iter().position(|w| w.window == target.window)
    }

    fn persist_route(&self, mw: &MainWindow, uri: &str) {
        let Some(route) = Url::parse(uri).and_then(|u| navigation::route_of(&u, &self.base_url())) else { return };
        let Some(index) = self.index_of(mw) else { return };
        let geometry = self.geometry_of(mw, index);
        let _ = RoutePersistence::new(&mut self.settings.borrow_mut()).save_route(index, &route, Some(&geometry));
    }

    // Wayland gives no window position, so only size and maximized state are meaningful.
    fn geometry_of(&self, mw: &MainWindow, index: usize) -> SavedWindowState {
        let previous = self.settings.borrow().current.windows.get(index).cloned().unwrap_or_default();
        if mw.window.is_maximized() {
            return SavedWindowState { is_maximized: true, ..previous };
        }
        SavedWindowState {
            width: f64::from(mw.window.width()),
            height: f64::from(mw.window.height()),
            is_maximized: false,
            ..previous
        }
    }

    fn on_window_closed(&self, mw: &MainWindow) {
        let Some(index) = self.index_of(mw) else { return };
        let was_last = self.windows.borrow().len() == 1;
        self.windows.borrow_mut().remove(index);
        // The last window keeps its route so the next launch restores it.
        if !was_last {
            let _ = RoutePersistence::new(&mut self.settings.borrow_mut()).remove_route(index);
        }
    }

    // ---- navigation policy ---------------------------------------------------------------

    fn decide_policy(self: &Rc<Self>, decision: &webkit6::PolicyDecision, kind: PolicyDecisionType) -> bool {
        let new_window = match kind {
            PolicyDecisionType::NavigationAction => false,
            PolicyDecisionType::NewWindowAction => true,
            _ => return false,
        };
        let Some(nav) = decision.downcast_ref::<webkit6::NavigationPolicyDecision>() else { return false };
        let uri = nav.navigation_action().and_then(|a| a.request()).and_then(|r| r.uri()).map(|u| u.to_string());
        let Some(uri) = uri else { return false };

        match navigation::decide(&uri, &self.base_url()) {
            Decision::Allow if !new_window => decision.use_(),
            Decision::Allow => {
                decision.ignore();
                let route = Url::parse(&uri).map(|u| u.path_and_query());
                self.open_main_window(route.as_deref(), None);
            }
            Decision::OpenExternally => {
                decision.ignore();
                self.open_externally(&uri);
            }
        }
        true
    }

    pub fn open_externally(&self, uri: &str) {
        if let Err(e) = gio::AppInfo::launch_default_for_uri(uri, gio::AppLaunchContext::NONE) {
            self.log(Level::Warning, &format!("Could not open {uri}: {e}"));
        }
    }

    // ---- menu actions --------------------------------------------------------------------

    /// The web app owns these shortcuts, so the menu sends the key press to it.
    pub fn inject_key(&self, key: &str, code: &str, key_code: u32, shift: bool) {
        let Some(mw) = self.active_window() else { return };
        let script = format!(
            "document.dispatchEvent(new KeyboardEvent('keydown', {{ key: '{key}', code: '{code}', keyCode: {key_code}, ctrlKey: true, shiftKey: {shift}, bubbles: true }}))"
        );
        mw.webview.evaluate_javascript(&script, None, None, gio::Cancellable::NONE, |_| {});
    }

    pub fn open_developer_tools(&self) {
        let Some(mw) = self.active_window() else { return };
        if let Some(settings) = WebViewExt::settings(&mw.webview) {
            settings.set_enable_developer_extras(true);
        }
        if let Some(inspector) = mw.webview.inspector() {
            inspector.show();
        }
    }

    pub fn open_current_in_browser(&self) {
        if let Some(uri) = self.active_window().and_then(|mw| mw.webview.uri()) {
            self.open_externally(&uri);
        }
    }

    /// Local mode: the web app does the work. Remote mode: download the file and open it here.
    pub fn edit_file_in_editor(self: &Rc<Self>) {
        let Some(mw) = self.active_window() else { return };
        if self.settings.borrow().current.mode == RuntimeMode::Local {
            return self.inject_key("e", "KeyE", 69, false);
        }
        let file = mw.webview.uri().and_then(|u| Url::parse(&u)).and_then(|u| u.query_param("f"));
        let Some(file) = file else {
            return self.show_error(self.t(Key::SelectFileFirst));
        };
        let (base, temp) = (self.base_url(), self.paths.temp_folder());
        let app = self.clone();
        glib::spawn_future_local(async move {
            let result = gio::spawn_blocking(move || download::download(&file, &base, &temp, &SoupHttpClient, None)).await;
            match result {
                Ok(Ok(path)) => app.open_file(&path),
                Ok(Err(message)) => {
                    app.log(Level::Error, &format!("Download failed: {message}"));
                    app.show_error(&format!("Download failed: {message}"));
                }
                Err(_) => app.show_error("The download thread panicked."),
            }
        });
    }

    fn open_file(&self, path: &PathBuf) {
        let parent = self.adw.active_window();
        gtk::FileLauncher::new(Some(&gio::File::for_path(path))).launch(parent.as_ref(), gio::Cancellable::NONE, |_| {});
    }

    // ---- file watcher --------------------------------------------------------------------

    fn start_file_watcher(self: &Rc<Self>) {
        let app = self.clone();
        let watcher = FileWatcher::start(&self.paths.temp_folder(), move |path| {
            app.log(Level::Info, &format!("File changed in workspace: {}", path.display()));
        });
        *self.watcher.borrow_mut() = Some(watcher);
    }
}
