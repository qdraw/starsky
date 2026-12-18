use crate::http::HttpClient;
use crate::url::Url;
use std::time::Duration;

const TIMEOUT: Duration = Duration::from_secs(10);

#[derive(Debug, Clone, PartialEq, Eq)]
pub struct UrlValidationResult {
    pub success: bool,
    pub error: Option<String>,
}

impl UrlValidationResult {
    fn ok() -> Self {
        Self { success: true, error: None }
    }

    fn fail(message: impl Into<String>) -> Self {
        Self { success: false, error: Some(message.into()) }
    }
}

/// Accepts a server whose `/api/health` answers 200 or 503 (503 = reachable but unhealthy).
pub fn validate(url: &str, http: &dyn HttpClient) -> UrlValidationResult {
    let url = url.trim().trim_end_matches('/');
    let Some(parsed) = Url::parse(url) else {
        return UrlValidationResult::fail("Invalid URL format");
    };
    if !parsed.is_web_scheme() {
        return UrlValidationResult::fail("URL must use http or https");
    }
    match http.get(&format!("{url}/api/health"), TIMEOUT, None) {
        Ok(r) if r.status == 200 || r.status == 503 => UrlValidationResult::ok(),
        Ok(r) => UrlValidationResult::fail(format!("Server returned {}", r.status)),
        Err(e) => UrlValidationResult::fail(e),
    }
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::http::fakes::FakeHttpClient;

    #[test]
    fn rejects_invalid_format_and_scheme_without_a_request() {
        let http = FakeHttpClient::default();
        assert_eq!(validate("not a url", &http).error.as_deref(), Some("Invalid URL format"));
        assert_eq!(validate("ftp://h", &http).error.as_deref(), Some("URL must use http or https"));
        assert!(http.requests.borrow().is_empty());
    }

    #[test]
    fn accepts_200_and_503_and_strips_trailing_slash() {
        let http = FakeHttpClient::default().with("http://h/api/health", 200, b"").with("http://s/api/health", 503, b"");
        assert!(validate("http://h/", &http).success);
        assert!(validate("http://s", &http).success);
    }

    #[test]
    fn rejects_other_statuses_and_network_errors() {
        let http = FakeHttpClient::default().with("http://h/api/health", 404, b"").failing("http://x/api/health", "refused");
        assert_eq!(validate("http://h", &http).error.as_deref(), Some("Server returned 404"));
        assert_eq!(validate("http://x", &http).error.as_deref(), Some("refused"));
    }
}
