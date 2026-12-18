use std::time::Duration;

#[derive(Debug, Clone, PartialEq, Eq)]
pub struct HttpResponse {
    pub status: u16,
    pub body: Vec<u8>,
}

/// Blocking HTTP GET. The core crate has no TLS stack, so the GTK head supplies the real
/// implementation (libsoup) and tests supply `FakeHttpClient`.
pub trait HttpClient {
    fn get(&self, url: &str, timeout: Duration, cookie_header: Option<&str>) -> Result<HttpResponse, String>;
}

#[cfg(test)]
pub mod fakes {
    use super::*;
    use std::cell::RefCell;

    /// Answers by exact URL and records every request it receives.
    #[derive(Default)]
    pub struct FakeHttpClient {
        pub responses: Vec<(String, Result<HttpResponse, String>)>,
        pub requests: RefCell<Vec<String>>,
    }

    impl FakeHttpClient {
        pub fn with(mut self, url: &str, status: u16, body: &[u8]) -> Self {
            self.responses.push((url.into(), Ok(HttpResponse { status, body: body.to_vec() })));
            self
        }

        pub fn failing(mut self, url: &str, error: &str) -> Self {
            self.responses.push((url.into(), Err(error.into())));
            self
        }
    }

    impl HttpClient for FakeHttpClient {
        fn get(&self, url: &str, _timeout: Duration, _cookie: Option<&str>) -> Result<HttpResponse, String> {
            self.requests.borrow_mut().push(url.to_string());
            self.responses
                .iter()
                .find(|(u, _)| u == url)
                .map(|(_, r)| r.clone())
                .unwrap_or_else(|| Err(format!("no fake response for {url}")))
        }
    }
}
