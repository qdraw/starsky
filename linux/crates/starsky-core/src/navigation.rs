use crate::settings::{RuntimeMode, DEFAULT_ROUTE};
use crate::url::Url;

/// The origin must match the current base URL (Local: `localhost:{port}`, Remote: the server).
/// Without a base URL only `localhost` is allowed. In Remote mode other local services stay
/// outside the app, and in Local mode only the backend's own port is allowed.
pub fn is_allowed_origin(uri: &Url, base_url: &str) -> bool {
    let Some(base) = Url::parse(base_url).filter(|_| !base_url.is_empty()) else {
        return uri.host == "localhost";
    };
    uri.host == base.host && is_same_site(uri, &base)
}

// A server behind a proxy often redirects https://host to http://host/account/login. That is
// still the same site, so a scheme change on default ports must stay in the window.
fn is_same_site(uri: &Url, base: &Url) -> bool {
    if uri.scheme == base.scheme {
        return uri.port() == base.port();
    }
    uri.is_default_port() && base.is_default_port() && uri.is_web_scheme() && base.is_web_scheme()
}

#[derive(Debug, Clone, PartialEq, Eq)]
pub enum Decision {
    /// Stays in the web view (or opens as an in-app window for `target=_blank`).
    Allow,
    /// Leaves the app: handed to the system browser / default handler.
    OpenExternally,
}

/// Policy for every navigation of the web view. Browser-internal schemes (`about:`, `blob:`,
/// `data:`) carry no origin and must keep working, e.g. for in-page downloads.
pub fn decide(uri: &str, base_url: &str) -> Decision {
    match Url::parse(uri) {
        Some(u) if is_allowed_origin(&u, base_url) => Decision::Allow,
        Some(_) => Decision::OpenExternally,
        None if ["about:", "blob:", "data:"].iter().any(|s| uri.starts_with(s)) => Decision::Allow,
        None => Decision::OpenExternally,
    }
}

pub fn build_start_url(base_url: &str, route: Option<&str>) -> String {
    let route = route.filter(|r| !r.trim().is_empty()).unwrap_or(DEFAULT_ROUTE);
    let sep = if route.starts_with('/') || route.starts_with('?') { "" } else { "/" };
    format!("{}{sep}{route}", base_url.trim_end_matches('/'))
}

pub fn effective_base_url(mode: RuntimeMode, remote_base_url: &str, local_port: Option<u16>) -> String {
    match (mode, local_port) {
        (RuntimeMode::Local, Some(port)) => format!("http://localhost:{port}"),
        _ => remote_base_url.trim_end_matches('/').to_string(),
    }
}

/// Route to persist for a page: path + query + fragment, or `None` for pages outside the app.
pub fn route_of(uri: &Url, base_url: &str) -> Option<String> {
    is_allowed_origin(uri, base_url).then(|| uri.path_and_query())
}

#[cfg(test)]
mod tests {
    use super::*;

    fn allowed(url: &str, base: &str) -> bool {
        is_allowed_origin(&Url::parse(url).unwrap(), base)
    }

    #[test]
    fn localhost_is_allowed_without_base_or_on_the_backend_port() {
        assert!(allowed("http://localhost:1234/x", ""));
        assert!(allowed("http://LOCALHOST:1234/x", "http://localhost:1234"));
        assert!(!allowed("http://localhost:9999/x", "http://localhost:1234"));
        assert!(!allowed("http://localhost:9999/x", "https://other.example"));
    }

    #[test]
    fn other_hosts_need_a_matching_remote() {
        assert!(!allowed("https://example.com", ""));
        assert!(allowed("https://photos.example.com/a", "https://photos.example.com"));
        assert!(!allowed("https://evil.example.com", "https://photos.example.com"));
        assert!(!allowed("https://photos.example.com.evil.com", "https://photos.example.com"));
        assert!(!allowed("https://photos.example.com:8443", "https://photos.example.com"));
    }

    #[test]
    fn scheme_change_on_default_ports_stays_in_window() {
        assert!(allowed("http://photos.example.com/account/login", "https://photos.example.com"));
        assert!(!allowed("http://photos.example.com:8080/", "https://photos.example.com"));
        assert!(!allowed("ftp://photos.example.com/", "https://photos.example.com"));
    }

    #[test]
    fn decides_per_navigation() {
        assert_eq!(decide("http://localhost:5/x", ""), Decision::Allow);
        assert_eq!(decide("https://example.com", "https://photos.example.com"), Decision::OpenExternally);
        assert_eq!(decide("blob:http://localhost:5/abc", ""), Decision::Allow);
        assert_eq!(decide("about:blank", ""), Decision::Allow);
        assert_eq!(decide("mailto:a@b.c", ""), Decision::OpenExternally);
    }

    #[test]
    fn builds_start_url() {
        assert_eq!(build_start_url("http://h/", None), "http://h?f=/");
        assert_eq!(build_start_url("http://h", Some("/a?f=/x")), "http://h/a?f=/x");
        assert_eq!(build_start_url("http://h", Some("a")), "http://h/a");
        assert_eq!(build_start_url("http://h", Some("  ")), "http://h?f=/");
    }

    #[test]
    fn effective_base_url_follows_mode() {
        assert_eq!(effective_base_url(RuntimeMode::Local, "http://r/", Some(99)), "http://localhost:99");
        assert_eq!(effective_base_url(RuntimeMode::Remote, "http://r/", Some(99)), "http://r");
    }

    #[test]
    fn route_only_for_app_pages() {
        let u = Url::parse("http://localhost:1/?f=/a#x").unwrap();
        assert_eq!(route_of(&u, "").as_deref(), Some("/?f=/a#x"));
        assert_eq!(route_of(&Url::parse("https://other.example/").unwrap(), ""), None);
    }
}
