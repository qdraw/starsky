//! Connection settings window; mirrors `SettingsWindowController` (`mac/SPEC.md` section 5.3).

use crate::app::App;
use crate::http::SoupHttpClient;
use gtk4 as gtk;
use gtk4::prelude::*;
use gtk4::{gio, glib};
use libadwaita as adw;
use starsky_core::remote_url;
use starsky_core::settings::RuntimeMode;
use std::rc::Rc;

pub fn open(app: &Rc<App>, parent: Option<&gtk::Window>, initial_message: Option<&str>) {
    let settings = app.settings.borrow().current.clone();

    let local = gtk::CheckButton::with_label("Local (bundled backend)");
    let remote = gtk::CheckButton::with_label("Remote (existing server)");
    remote.set_group(Some(&local));
    local.set_active(settings.mode == RuntimeMode::Local);
    remote.set_active(settings.mode == RuntimeMode::Remote);

    let url = gtk::Entry::builder()
        .placeholder_text("https://photos.example.com")
        .text(&settings.remote_base_url)
        .sensitive(settings.mode == RuntimeMode::Remote)
        .build();
    let save_url = gtk::Button::with_label("Save URL");
    save_url.set_sensitive(settings.mode == RuntimeMode::Remote);
    let folder = gtk::Entry::builder().placeholder_text("Default").text(&settings.storage_folder).build();
    let save_folder = gtk::Button::with_label("Save folder");
    let status = gtk::Label::builder().wrap(true).xalign(0.0).build();
    if let Some(message) = initial_message {
        show_status(&status, message, true);
    }

    let hint = gtk::Label::builder()
        .label("The photo folder applies the next time the application starts.")
        .css_classes(["dim-label", "caption"])
        .wrap(true)
        .xalign(0.0)
        .build();
    let content = gtk::Box::builder().orientation(gtk::Orientation::Vertical).spacing(10).margin_top(18).margin_bottom(18).margin_start(18).margin_end(18).build();
    for w in [
        heading("Connection").upcast_ref::<gtk::Widget>(),
        local.upcast_ref(),
        remote.upcast_ref(),
        heading("Server URL").upcast_ref(),
        url.upcast_ref(),
        save_url.upcast_ref(),
        heading("Photo folder (Local mode)").upcast_ref(),
        folder.upcast_ref(),
        save_folder.upcast_ref(),
        hint.upcast_ref(),
        status.upcast_ref(),
    ] {
        content.append(w);
    }

    let toolbar = adw::ToolbarView::new();
    toolbar.add_top_bar(&adw::HeaderBar::new());
    toolbar.set_content(Some(&content));
    let window = adw::Window::builder()
        .title("Connection Settings")
        .default_width(380)
        .default_height(480)
        .resizable(false)
        .modal(parent.is_some())
        .content(&toolbar)
        .build();
    window.set_application(Some(&app.adw));
    window.set_transient_for(parent);

    // Switching back to Local restarts everything on the bundled backend.
    local.connect_toggled(glib::clone!(
        #[strong]
        app,
        #[weak]
        url,
        #[weak]
        save_url,
        #[weak]
        status,
        move |button| {
            if !button.is_active() {
                return;
            }
            url.set_sensitive(false);
            save_url.set_sensitive(false);
            if app.settings.borrow().current.mode == RuntimeMode::Local {
                return;
            }
            app.settings.borrow_mut().current.mode = RuntimeMode::Local;
            app.save_settings();
            show_status(&status, "Starting the local backend…", false);
            let (app, status) = (app.clone(), status.clone());
            glib::spawn_future_local(async move {
                match app.switch_to_local().await {
                    Ok(()) => show_status(&status, "Setting is saved", false),
                    Err(e) => show_status(&status, &e, true),
                }
            });
        }
    ));
    remote.connect_toggled(glib::clone!(
        #[strong]
        app,
        #[weak]
        url,
        #[weak]
        save_url,
        move |button| {
            if !button.is_active() {
                return;
            }
            url.set_sensitive(true);
            save_url.set_sensitive(true);
            app.settings.borrow_mut().current.mode = RuntimeMode::Remote;
            app.save_settings();
        }
    ));

    save_url.connect_clicked(glib::clone!(
        #[strong]
        app,
        #[weak]
        url,
        #[weak]
        status,
        move |button| {
            let candidate = url.text().trim().trim_end_matches('/').to_string();
            button.set_sensitive(false);
            show_status(&status, "Checking the server…", false);
            let (app, button, status) = (app.clone(), button.clone(), status.clone());
            glib::spawn_future_local(async move {
                let checked = candidate.clone();
                let result = gio::spawn_blocking(move || remote_url::validate(&checked, &SoupHttpClient)).await;
                button.set_sensitive(true);
                match result {
                    Ok(r) if r.success => {
                        app.settings.borrow_mut().current.remote_base_url = candidate;
                        app.save_settings();
                        show_status(&status, "Setting is saved", false);
                        app.reopen_all();
                    }
                    Ok(r) => show_status(&status, r.error.as_deref().unwrap_or("Invalid URL"), true),
                    Err(_) => show_status(&status, "The check failed unexpectedly.", true),
                }
            });
        }
    ));

    save_folder.connect_clicked(glib::clone!(
        #[strong]
        app,
        #[weak]
        folder,
        #[weak]
        status,
        move |_| {
            app.settings.borrow_mut().current.storage_folder = folder.text().trim().to_string();
            app.save_settings();
            show_status(&status, "Setting is saved", false);
        }
    ));

    window.present();
}

fn heading(text: &str) -> gtk::Label {
    gtk::Label::builder().label(text).xalign(0.0).css_classes(["heading"]).build()
}

fn show_status(label: &gtk::Label, message: &str, is_error: bool) {
    label.set_label(message);
    label.remove_css_class("error");
    label.remove_css_class("success");
    label.add_css_class(if is_error { "error" } else { "success" });
}
