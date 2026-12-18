use starsky_core::http::{HttpClient, HttpResponse};
use std::time::Duration;
use webkit6::glib::translate::IntoGlib;
use webkit6::gio;
use webkit6::soup;
use webkit6::soup::prelude::*;

/// libsoup-backed client, so https servers work without a TLS crate. Blocking: call it from
/// `gio::spawn_blocking`, never from the UI thread.
pub struct SoupHttpClient;

impl HttpClient for SoupHttpClient {
    fn get(&self, url: &str, timeout: Duration, cookie_header: Option<&str>) -> Result<HttpResponse, String> {
        let session = soup::Session::new();
        session.set_timeout(timeout.as_secs() as u32);
        let message = soup::Message::new("GET", url).map_err(|e| format!("invalid URL {url}: {e}"))?;
        if let (Some(cookie), Some(headers)) = (cookie_header, message.request_headers()) {
            headers.append("Cookie", cookie);
        }
        let stream = session.send(&message, gio::Cancellable::NONE).map_err(|e| e.to_string())?;
        let mut body = Vec::new();
        loop {
            let chunk = stream.read_bytes(64 * 1024, gio::Cancellable::NONE).map_err(|e| e.to_string())?;
            if chunk.is_empty() {
                break;
            }
            body.extend_from_slice(&chunk);
        }
        Ok(HttpResponse { status: message.status().into_glib() as u16, body })
    }
}
