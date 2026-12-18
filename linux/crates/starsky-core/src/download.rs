use crate::http::HttpClient;
use crate::url::percent_encode;
use std::path::{Component, Path, PathBuf};
use std::time::Duration;

const TIMEOUT: Duration = Duration::from_secs(60);

/// Downloads a photo (and its XMP sidecar, best effort) into `temp_folder`, mirroring the server
/// folder structure, and returns the local path. Opening it is left to the caller.
pub fn download(
    starsky_path: &str,
    base_url: &str,
    temp_folder: &Path,
    http: &dyn HttpClient,
    cookie_header: Option<&str>,
) -> Result<PathBuf, String> {
    let base = base_url.trim_end_matches('/');
    let relative = safe_relative_path(starsky_path)?;
    let f = percent_encode(starsky_path);
    let get = |url: String| http.get(&url, TIMEOUT, cookie_header);

    // 1. The file must exist on the server.
    let info = get(format!("{base}/starsky/api/index?f={f}"))?;
    if info.status != 200 {
        return Err(format!("Server returned {} for {starsky_path}", info.status));
    }

    let final_path = temp_folder.join(&relative);
    let dir = final_path.parent().unwrap_or(temp_folder);
    std::fs::create_dir_all(dir).map_err(|e| format!("cannot create {}: {e}", dir.display()))?;

    // 2. Original first, so a failing photo download leaves no lone sidecar behind.
    // Written under a .tmp name so the file watcher ignores the partial file.
    let photo = get(format!("{base}/starsky/api/download-photo?isThumbnail=false&f={f}&cache=false"))?;
    if photo.status != 200 {
        return Err(format!("Server returned {} for {starsky_path}", photo.status));
    }

    // 3. Sidecar: a missing or failing sidecar must not block the download. It is written
    // before the photo is moved into place, so the editor never opens a photo without it.
    if let Ok(r) = get(format!("{base}/starsky/api/download-sidecar?f={f}")) {
        if r.status == 200 && !r.body.is_empty() {
            let name = final_path.file_stem().unwrap_or_default().to_string_lossy().into_owned() + ".xmp";
            let _ = std::fs::write(dir.join(name), r.body);
        }
    }

    let mut tmp = final_path.clone().into_os_string();
    tmp.push(".tmp");
    let tmp = PathBuf::from(tmp);
    std::fs::write(&tmp, photo.body).map_err(|e| format!("cannot write {}: {e}", tmp.display()))?;
    std::fs::rename(&tmp, &final_path).map_err(|e| format!("cannot move {}: {e}", tmp.display()))?;
    Ok(final_path)
}

/// The path comes from a URL, so it must not be able to leave the temp folder.
fn safe_relative_path(starsky_path: &str) -> Result<PathBuf, String> {
    let relative = Path::new(starsky_path.trim_start_matches(['/', '\\']));
    let safe = relative.components().all(|c| matches!(c, Component::Normal(_)));
    if relative.as_os_str().is_empty() || !safe {
        return Err(format!("Invalid file path: {starsky_path}"));
    }
    Ok(relative.to_path_buf())
}

#[cfg(test)]
mod tests {
    use super::*;
    use crate::http::fakes::FakeHttpClient;

    fn temp(name: &str) -> PathBuf {
        let dir = std::env::temp_dir().join(format!("starsky-download-{}-{name}", std::process::id()));
        let _ = std::fs::remove_dir_all(&dir);
        dir
    }

    const INDEX: &str = "http://h/starsky/api/index?f=%2Fa%2Fb.jpg";
    const SIDECAR: &str = "http://h/starsky/api/download-sidecar?f=%2Fa%2Fb.jpg";
    const PHOTO: &str = "http://h/starsky/api/download-photo?isThumbnail=false&f=%2Fa%2Fb.jpg&cache=false";

    #[test]
    fn downloads_photo_and_sidecar_into_mirrored_folder() {
        let dir = temp("ok");
        let http = FakeHttpClient::default().with(INDEX, 200, b"{}").with(SIDECAR, 200, b"xmp").with(PHOTO, 200, b"jpg");
        let path = download("/a/b.jpg", "http://h/", &dir, &http, None).unwrap();
        assert_eq!(path, dir.join("a/b.jpg"));
        assert_eq!(std::fs::read(&path).unwrap(), b"jpg");
        assert_eq!(std::fs::read(dir.join("a/b.xmp")).unwrap(), b"xmp");
        assert!(!dir.join("a/b.jpg.tmp").exists());
    }

    #[test]
    fn missing_sidecar_is_not_an_error() {
        let dir = temp("nosidecar");
        let http = FakeHttpClient::default().with(INDEX, 200, b"{}").with(SIDECAR, 404, b"").with(PHOTO, 200, b"jpg");
        assert!(download("/a/b.jpg", "http://h", &dir, &http, None).is_ok());
        assert!(!dir.join("a/b.xmp").exists());
    }

    #[test]
    fn unknown_file_fails_before_downloading() {
        let dir = temp("unknown");
        let http = FakeHttpClient::default().with(INDEX, 404, b"");
        let err = download("/a/b.jpg", "http://h", &dir, &http, None).unwrap_err();
        assert!(err.contains("404"), "{err}");
        assert_eq!(http.requests.borrow().len(), 1);
    }

    #[test]
    fn failing_photo_download_leaves_no_file() {
        let dir = temp("photofail");
        let http = FakeHttpClient::default().with(INDEX, 200, b"{}").with(PHOTO, 500, b"");
        assert!(download("/a/b.jpg", "http://h", &dir, &http, None).is_err());
        assert!(!dir.join("a/b.jpg").exists());
    }

    #[test]
    fn rejects_paths_that_escape_the_temp_folder() {
        let http = FakeHttpClient::default();
        for bad in ["/../etc/passwd", "/a/../../x", "", "/"] {
            assert!(download(bad, "http://h", &temp("escape"), &http, None).is_err(), "{bad}");
        }
        assert!(http.requests.borrow().is_empty());
    }
}
