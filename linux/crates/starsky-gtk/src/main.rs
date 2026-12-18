//! Phase 0 spike: libadwaita window + WebKitGTK that starts the Starsky backend (Local mode)
//! and shows its web UI. Not feature complete on purpose; see linux/PLAN.md.

use gtk4 as gtk;
use gtk4::{gio, glib};
use libadwaita as adw;

use starsky_core::backend::{find_backend_exe, Backend};
use starsky_core::paths::ApplicationPaths;
use std::cell::RefCell;
use std::rc::Rc;
use webkit6::prelude::*;

const APP_ID: &str = "nl.qdraw.starsky";

fn main() -> glib::ExitCode {
    let app = adw::Application::builder().application_id(APP_ID).build();
    // Owned here so that shutdown can stop the child process; Backend::drop kills it.
    let backend: Rc<RefCell<Option<Backend>>> = Rc::new(RefCell::new(None));

    app.connect_activate(glib::clone!(
        #[strong]
        backend,
        move |app| build_window(app, backend.clone())
    ));
    app.connect_shutdown(glib::clone!(
        #[strong]
        backend,
        move |_| {
            backend.borrow_mut().take();
        }
    ));
    app.run()
}

fn build_window(app: &adw::Application, backend: Rc<RefCell<Option<Backend>>>) {
    // Single instance: a second launch only brings the first window forward.
    if let Some(window) = app.active_window() {
        window.present();
        return;
    }

    let status = adw::StatusPage::builder()
        .title("Starting Starsky…")
        .icon_name("image-x-generic-symbolic")
        .build();
    let webview = webkit6::WebView::new();

    let stack = gtk::Stack::new();
    stack.add_named(&status, Some("status"));
    stack.add_named(&webview, Some("web"));

    let toolbar = adw::ToolbarView::new();
    toolbar.add_top_bar(&adw::HeaderBar::new());
    toolbar.set_content(Some(&stack));

    let window = adw::ApplicationWindow::builder()
        .application(app)
        .title("Starsky")
        .default_width(1280)
        .default_height(800)
        .content(&toolbar)
        .build();
    window.present();

    glib::spawn_future_local(glib::clone!(
        #[weak]
        stack,
        #[weak]
        status,
        #[weak]
        webview,
        async move {
            // Spawn here, on the main thread: the kernel's parent-death signal is tied to the
            // thread that spawned the child, and pool threads exit when idle.
            let spawned = match spawn_backend() {
                Ok(b) => b,
                Err(message) => return show_error(&status, &message),
            };
            // The health wait blocks for up to 60 s, so it must not run on the UI thread.
            match gio::spawn_blocking(move || spawned.wait_until_healthy()).await {
                Ok(Ok(healthy)) => {
                    webview.load_uri(&healthy.url());
                    *backend.borrow_mut() = Some(healthy);
                    stack.set_visible_child_name("web");
                }
                Ok(Err(message)) => show_error(&status, &message),
                Err(_) => show_error(&status, "the startup thread panicked"),
            }
        }
    ));
}

fn spawn_backend() -> Result<Backend, String> {
    let exe_dir = std::env::current_exe()
        .ok()
        .and_then(|p| p.parent().map(|d| d.to_path_buf()))
        .unwrap_or_default();
    let exe = find_backend_exe(std::env::var("STARSKY_BACKEND").ok().as_deref(), &exe_dir)
        .ok_or_else(|| {
            "Starsky backend not found. Set STARSKY_BACKEND or place runtime-starsky-linux-x64 next to the app."
                .to_string()
        })?;
    // Spike: photo root from the environment; a settings UI replaces this in phase 2.
    let storage = std::env::var("STARSKY_STORAGE_FOLDER").ok();
    Backend::spawn(&exe, &ApplicationPaths::system(), storage.as_deref())
}

fn show_error(status: &adw::StatusPage, message: &str) {
    status.set_icon_name(Some("dialog-error-symbolic"));
    status.set_title("Could not start Starsky");
    status.set_description(Some(message));
}
