//! GTK4/libadwaita shell around the Starsky backend. Behaviour follows `mac/SPEC.md`; the menu
//! bar becomes a hamburger menu, as is usual on GNOME. See linux/PLAN.md.

mod app;
mod http;
mod settings_dialog;
mod watcher;

use app::App;
use gtk4 as gtk;
use gtk4::prelude::*;
use gtk4::{gio, glib};
use starsky_core::i18n::{tr, Key, Lang};
use libadwaita as adw;

const APP_ID: &str = "nl.qdraw.starsky";
const DOCS_URL: &str = "https://docs.qdraw.nl/";
const RELEASES_URL: &str = "https://github.com/qdraw/starsky/releases";

fn main() -> glib::ExitCode {
    let adw_app = adw::Application::builder().application_id(APP_ID).build();
    let app = App::new(adw_app.clone());

    register_actions(&app);
    adw_app.set_accels_for_action("app.new-window", &["<Control>n"]);
    adw_app.set_accels_for_action("app.reload-all", &["<Control><Shift>r", "F5"]);
    adw_app.set_accels_for_action("app.edit-file", &["<Control>e"]);
    adw_app.set_accels_for_action("app.application-settings", &["<Control><Shift>k"]);
    adw_app.set_accels_for_action("app.developer-tools", &["<Control><Alt>i"]);
    adw_app.set_accels_for_action("app.quit", &["<Control>q"]);

    adw_app.connect_activate(glib::clone!(
        #[strong]
        app,
        move |_| app.activate()
    ));
    adw_app.connect_shutdown(glib::clone!(
        #[strong]
        app,
        move |_| app.shutdown()
    ));
    adw_app.run()
}

fn register_actions(app: &std::rc::Rc<App>) {
    let add = |name: &str, f: Box<dyn Fn(&std::rc::Rc<App>)>| {
        let action = gio::SimpleAction::new(name, None);
        let handler_app = app.clone();
        action.connect_activate(move |_, _| f(&handler_app));
        app.adw.add_action(&action);
    };

    add("new-window", Box::new(|a| a.open_main_window(None, None)));
    add("reload-all", Box::new(|a| a.reload_all()));
    add("edit-file", Box::new(|a| a.edit_file_in_editor()));
    add(
        "connection-settings",
        Box::new(|a| settings_dialog::open(a, a.adw.active_window().as_ref(), None)),
    );
    add("application-settings", Box::new(|a| a.inject_key("k", "KeyK", 75, true)));
    add("developer-tools", Box::new(|a| a.open_developer_tools()));
    add("open-in-browser", Box::new(|a| a.open_current_in_browser()));
    add("documentation", Box::new(|a| a.open_externally(DOCS_URL)));
    add("release-overview", Box::new(|a| a.open_externally(RELEASES_URL)));
    add("about", Box::new(|a| show_about(a)));
    add("quit", Box::new(|a| a.adw.quit()));
}

fn show_about(app: &App) {
    let about = adw::AboutWindow::builder()
        .application_name("Starsky")
        .application_icon(APP_ID)
        .version(app::APP_VERSION)
        .website(DOCS_URL)
        .license_type(gtk::License::MitX11)
        .build();
    about.set_transient_for(app.adw.active_window().as_ref());
    about.present();
}

/// Menu model for the header bar; the labels follow the macOS menu bar.
pub fn primary_menu(lang: Lang) -> gio::Menu {
    let t = |key: Key| Some(tr(lang, key));
    let menu = gio::Menu::new();
    let file = gio::Menu::new();
    file.append(t(Key::NewWindow), Some("app.new-window"));
    file.append(t(Key::ReloadAll), Some("app.reload-all"));
    file.append(t(Key::EditFile), Some("app.edit-file"));
    menu.append_section(None, &file);

    let starsky = gio::Menu::new();
    starsky.append(t(Key::ConnectionSettings), Some("app.connection-settings"));
    starsky.append(t(Key::ApplicationSettings), Some("app.application-settings"));
    menu.append_section(None, &starsky);

    let view = gio::Menu::new();
    view.append(t(Key::DeveloperTools), Some("app.developer-tools"));
    view.append(t(Key::OpenInBrowser), Some("app.open-in-browser"));
    menu.append_section(None, &view);

    let help = gio::Menu::new();
    help.append(t(Key::Documentation), Some("app.documentation"));
    help.append(t(Key::ReleaseOverview), Some("app.release-overview"));
    help.append(t(Key::About), Some("app.about"));
    help.append(t(Key::Quit), Some("app.quit"));
    menu.append_section(None, &help);
    menu
}
