use crate::paths::ApplicationPaths;
use crate::port::find_free_port;
use std::io::{Read, Write};
use std::net::{TcpStream, ToSocketAddrs};
use std::path::{Path, PathBuf};
use std::process::{Child, Command, Stdio};
use std::time::{Duration, Instant};

/// Same budget as the Windows app.
pub const HEALTH_TIMEOUT: Duration = Duration::from_secs(60);
const RUNTIME_DIR: &str = "runtime-starsky-linux-x64";

/// A running Local-mode backend. Dropping it stops the child process.
pub struct Backend {
    child: Child,
    port: u16,
}

impl Backend {
    pub fn port(&self) -> u16 {
        self.port
    }

    /// True once the child has exited, e.g. after a crash.
    pub fn has_exited(&mut self) -> bool {
        !matches!(self.child.try_wait(), Ok(None))
    }

    pub fn url(&self) -> String {
        format!("http://localhost:{}", self.port)
    }

    /// Finds a free port, starts the backend and waits until `/api/health` answers 200.
    pub fn start_and_wait(exe: &Path, paths: &ApplicationPaths, storage_folder: Option<&str>) -> Result<Self, String> {
        Self::spawn(exe, paths, storage_folder)?.wait_until_healthy()
    }

    /// Starts the backend without waiting. Call this from the thread that should "own" the
    /// child: on Linux the kernel stops the backend when that thread ends (see `die_with_parent`).
    ///
    /// `storage_folder` is the photo root. Without it the backend uses a folder next to its own
    /// binary, which is read-only inside Flatpak.
    pub fn spawn(exe: &Path, paths: &ApplicationPaths, storage_folder: Option<&str>) -> Result<Self, String> {
        let port = find_free_port().map_err(|e| format!("no free port: {e}"))?;
        Self::spawn_on_port(exe, paths, storage_folder, port)
    }

    /// Like `spawn` on a known port; used to restart a crashed backend under the same URL.
    pub fn spawn_on_port(exe: &Path, paths: &ApplicationPaths, storage_folder: Option<&str>, port: u16) -> Result<Self, String> {
        for dir in [&paths.config_dir, &paths.data_dir, &paths.temp_folder(), &paths.thumbnail_temp_folder()] {
            std::fs::create_dir_all(dir).map_err(|e| format!("cannot create {}: {e}", dir.display()))?;
        }

        let mut cmd = Command::new(exe);
        cmd.current_dir(exe.parent().unwrap_or(Path::new(".")))
            .stdin(Stdio::null())
            .stdout(Stdio::inherit())
            .stderr(Stdio::inherit());
        for (k, v) in environment(port, paths, storage_folder) {
            cmd.env(k, v);
        }
        die_with_parent(&mut cmd);
        let child = cmd.spawn().map_err(|e| format!("cannot start {}: {e}", exe.display()))?;
        Ok(Backend { child, port })
    }

    /// Blocks until the backend is healthy. On failure `self` is dropped, which kills the child.
    pub fn wait_until_healthy(mut self) -> Result<Self, String> {
        self.wait_for_health(HEALTH_TIMEOUT)?;
        Ok(self)
    }

    fn wait_for_health(&mut self, timeout: Duration) -> Result<(), String> {
        let deadline = Instant::now() + timeout;
        while Instant::now() < deadline {
            if let Ok(Some(status)) = self.child.try_wait() {
                return Err(format!("backend exited early: {status}"));
            }
            // 127.0.0.1 like `find_free_port`; resolving "localhost" could pick ::1 only.
            if http_get_status("127.0.0.1", self.port, "/api/health") == Some(200) {
                return Ok(());
            }
            std::thread::sleep(Duration::from_millis(250));
        }
        Err(format!("backend did not become healthy within {}s", timeout.as_secs()))
    }
}

/// How long the backend gets to finish SQLite and thumbnail writes after SIGTERM.
const SHUTDOWN_GRACE: Duration = Duration::from_secs(5);

impl Backend {
    /// SIGTERM first so ASP.NET Core can shut down cleanly; SIGKILL only after the grace period.
    fn stop(&mut self) {
        if matches!(self.child.try_wait(), Ok(Some(_))) {
            return;
        }
        if send_sigterm(&self.child) {
            let deadline = Instant::now() + SHUTDOWN_GRACE;
            while Instant::now() < deadline {
                if matches!(self.child.try_wait(), Ok(Some(_))) {
                    return;
                }
                std::thread::sleep(Duration::from_millis(50));
            }
        }
        let _ = self.child.kill();
        let _ = self.child.wait();
    }
}

impl Drop for Backend {
    fn drop(&mut self) {
        self.stop();
    }
}

#[cfg(unix)]
fn send_sigterm(child: &Child) -> bool {
    const SIGTERM: i32 = 15;
    extern "C" {
        fn kill(pid: i32, sig: i32) -> i32;
    }
    // SAFETY: plain syscall on the pid of our own, not yet reaped child.
    unsafe { kill(child.id() as i32, SIGTERM) == 0 }
}

#[cfg(not(unix))]
fn send_sigterm(_child: &Child) -> bool {
    false
}

/// Asks the kernel to SIGTERM the backend when the spawning thread dies, so the backend cannot be
/// orphaned by SIGTERM/SIGKILL/crash of the shell (Drop only covers a normal exit).
#[cfg(target_os = "linux")]
fn die_with_parent(cmd: &mut Command) {
    use std::os::unix::process::CommandExt;
    const PR_SET_PDEATHSIG: i32 = 1;
    const SIGTERM: u64 = 15;
    extern "C" {
        fn prctl(option: i32, arg2: u64, ...) -> i32;
    }
    // SAFETY: prctl is async-signal-safe and only touches the child's own process state.
    unsafe {
        cmd.pre_exec(|| {
            prctl(PR_SET_PDEATHSIG, SIGTERM);
            Ok(())
        });
    }
}

#[cfg(not(target_os = "linux"))]
fn die_with_parent(_cmd: &mut Command) {}

/// Locates the bundled backend. `STARSKY_BACKEND` overrides everything (useful in development).
pub fn find_backend_exe(env_override: Option<&str>, exe_dir: &Path) -> Option<PathBuf> {
    let mut candidates: Vec<PathBuf> = Vec::new();
    if let Some(p) = env_override.filter(|p| !p.is_empty()) {
        candidates.push(PathBuf::from(p));
    }
    candidates.push(exe_dir.join(RUNTIME_DIR).join("starsky"));
    // .deb and .rpm install it under /usr/lib/starsky.
    candidates.push(PathBuf::from("/usr/lib/starsky").join(RUNTIME_DIR).join("starsky"));
    // Flatpak installs the backend under /app/lib/starsky.
    candidates.push(PathBuf::from("/app/lib/starsky").join(RUNTIME_DIR).join("starsky"));
    candidates.into_iter().find(|p| p.is_file())
}

/// Environment the backend needs in desktop mode; keys match the Windows `BackendService`.
pub fn environment(port: u16, paths: &ApplicationPaths, storage_folder: Option<&str>) -> Vec<(String, String)> {
    let s = |p: PathBuf| p.to_string_lossy().into_owned();
    let mut env = vec![
        ("ASPNETCORE_URLS".into(), format!("http://localhost:{port}")),
        ("app__appsettingspath".into(), s(paths.app_settings_file())),
        ("app__appsettingslocalpath".into(), s(paths.app_settings_local_file())),
        ("app__databaseConnection".into(), format!("Data Source={}", paths.database_file().display())),
        ("app__tempFolder".into(), s(paths.temp_folder())),
        ("app__thumbnailTempFolder".into(), s(paths.thumbnail_temp_folder())),
        ("app__NoAccountLocalhost".into(), "true".into()),
        ("app__UseLocalDesktop".into(), "true".into()),
        ("app__AccountRegisterDefaultRole".into(), "Administrator".into()),
        ("app__ThumbnailGenerationIntervalInMinutes".into(), "300".into()),
        ("app__Verbose".into(), "false".into()),
    ];
    if let Some(folder) = storage_folder.filter(|f| !f.is_empty()) {
        env.push(("app__storageFolder".into(), folder.to_string()));
    }
    env
}

/// Minimal HTTP/1.0 GET returning the status code, so the crate needs no HTTP dependency.
pub fn http_get_status(host: &str, port: u16, path: &str) -> Option<u16> {
    let addr = (host, port).to_socket_addrs().ok()?.next()?;
    let mut stream = TcpStream::connect_timeout(&addr, Duration::from_secs(2)).ok()?;
    stream.set_read_timeout(Some(Duration::from_secs(3))).ok()?;
    // One buffer, one write: `write!` straight onto the socket would send many tiny segments.
    let request = format!("GET {path} HTTP/1.0\r\nHost: {host}\r\nConnection: close\r\n\r\n");
    stream.write_all(request.as_bytes()).ok()?;
    let mut head = String::new();
    stream.take(256).read_to_string(&mut head).ok()?;
    parse_status_line(&head)
}

fn parse_status_line(response: &str) -> Option<u16> {
    response.lines().next()?.split_whitespace().nth(1)?.parse().ok()
}

#[cfg(test)]
mod tests {
    use super::*;
    use std::net::TcpListener;

    #[test]
    fn parses_status_line() {
        assert_eq!(parse_status_line("HTTP/1.1 200 OK\r\n"), Some(200));
        assert_eq!(parse_status_line("HTTP/1.1 503 Service Unavailable"), Some(503));
        assert_eq!(parse_status_line("garbage"), None);
        assert_eq!(parse_status_line(""), None);
    }

    #[test]
    fn environment_matches_windows_keys() {
        let paths = ApplicationPaths::from_env(|k| (k == "HOME").then(|| "/h".to_string()));
        let env = environment(1234, &paths, None);
        let get = |k: &str| env.iter().find(|(n, _)| n == k).map(|(_, v)| v.as_str());
        assert_eq!(get("app__storageFolder"), None);

        let with_storage = environment(1234, &paths, Some("/photos"));
        let storage = with_storage.iter().find(|(n, _)| n == "app__storageFolder").map(|(_, v)| v.as_str());
        assert_eq!(storage, Some("/photos"));
        assert_eq!(get("ASPNETCORE_URLS"), Some("http://localhost:1234"));
        assert_eq!(get("app__UseLocalDesktop"), Some("true"));
        assert_eq!(get("app__databaseConnection"), Some("Data Source=/h/.local/share/starsky/starsky.db"));
    }

    #[test]
    fn backend_exe_override_wins_and_missing_returns_none() {
        let dir = std::env::temp_dir().join(format!("starsky-core-test-{}", std::process::id()));
        std::fs::create_dir_all(&dir).unwrap();
        let exe = dir.join("fake-starsky");
        std::fs::write(&exe, "").unwrap();

        assert_eq!(find_backend_exe(Some(exe.to_str().unwrap()), &dir), Some(exe.clone()));
        assert_eq!(find_backend_exe(None, &dir), None);
        std::fs::remove_dir_all(&dir).unwrap();
    }

    #[test]
    fn http_get_status_reads_status_from_a_local_server() {
        let listener = TcpListener::bind(("127.0.0.1", 0)).unwrap();
        let port = listener.local_addr().unwrap().port();
        let server = std::thread::spawn(move || {
            let (mut s, _) = listener.accept().unwrap();
            // Read the whole request header first; closing with unread data would reset the connection.
            let mut request = Vec::new();
            let mut buf = [0u8; 256];
            while !request.windows(4).any(|w| w == b"\r\n\r\n") {
                let n = s.read(&mut buf).unwrap();
                assert!(n > 0, "client closed before finishing the request");
                request.extend_from_slice(&buf[..n]);
            }
            s.write_all(b"HTTP/1.0 200 OK\r\n\r\nok").unwrap();
        });
        assert_eq!(http_get_status("127.0.0.1", port, "/api/health"), Some(200));
        server.join().unwrap();
    }

    #[test]
    fn http_get_status_is_none_when_nothing_listens() {
        let port = find_free_port().unwrap();
        assert_eq!(http_get_status("127.0.0.1", port, "/"), None);
    }

    #[cfg(unix)]
    mod process {
        use super::*;
        use std::os::unix::fs::PermissionsExt;
        use std::sync::Mutex;

        // Writing a script and exec-ing it while another thread forks gives ETXTBSY, so the tests
        // that start a fake backend run one at a time.
        static SERIAL: Mutex<()> = Mutex::new(());

        struct Fixture {
            dir: PathBuf,
            exe: PathBuf,
            paths: ApplicationPaths,
        }

        impl Fixture {
            fn new(name: &str, script: &str) -> Self {
                let dir = std::env::temp_dir().join(format!("starsky-core-{name}-{}", std::process::id()));
                let _ = std::fs::remove_dir_all(&dir);
                std::fs::create_dir_all(&dir).unwrap();
                let exe = dir.join("fake-starsky");
                std::fs::write(&exe, format!("#!/bin/sh\n{script}\n")).unwrap();
                std::fs::set_permissions(&exe, std::fs::Permissions::from_mode(0o755)).unwrap();
                let home = dir.join("home").to_string_lossy().into_owned();
                let paths = ApplicationPaths::from_env(move |k| (k == "HOME").then(|| home.clone()));
                Fixture { dir, exe, paths }
            }
        }

        impl Drop for Fixture {
            fn drop(&mut self) {
                let _ = std::fs::remove_dir_all(&self.dir);
            }
        }

        fn serve_health(listener: TcpListener) {
            std::thread::spawn(move || {
                while let Ok((mut s, _)) = listener.accept() {
                    let mut buf = [0u8; 256];
                    let _ = s.read(&mut buf);
                    let _ = s.write_all(b"HTTP/1.0 200 OK\r\n\r\n");
                }
            });
        }

        #[test]
        fn start_and_wait_reports_an_early_exit() {
            let _lock = SERIAL.lock().unwrap_or_else(std::sync::PoisonError::into_inner);
            let f = Fixture::new("early-exit", "exit 3");
            let err = Backend::start_and_wait(&f.exe, &f.paths, None).err().unwrap();
            assert!(err.contains("backend exited early"), "{err}");
        }

        #[test]
        fn spawn_fails_for_a_missing_executable() {
            let _lock = SERIAL.lock().unwrap_or_else(std::sync::PoisonError::into_inner);
            let f = Fixture::new("missing-exe", "exit 0");
            let err = Backend::spawn(&f.dir.join("nope"), &f.paths, None).err().unwrap();
            assert!(err.contains("cannot start"), "{err}");
        }

        #[test]
        fn spawn_creates_the_application_folders_and_detects_exit() {
            let _lock = SERIAL.lock().unwrap_or_else(std::sync::PoisonError::into_inner);
            let f = Fixture::new("folders", "exit 0");
            let mut backend = Backend::spawn(&f.exe, &f.paths, Some("/photos")).unwrap();
            assert!(f.paths.temp_folder().is_dir());
            assert!(f.paths.thumbnail_temp_folder().is_dir());
            assert_eq!(backend.url(), format!("http://localhost:{}", backend.port()));
            let deadline = Instant::now() + Duration::from_secs(5);
            while !backend.has_exited() && Instant::now() < deadline {
                std::thread::sleep(Duration::from_millis(20));
            }
            assert!(backend.has_exited());
        }

        #[test]
        fn becomes_healthy_and_is_stopped_on_drop() {
            let _lock = SERIAL.lock().unwrap_or_else(std::sync::PoisonError::into_inner);
            let f = Fixture::new("healthy", "exec sleep 30");
            let listener = TcpListener::bind(("127.0.0.1", 0)).unwrap();
            let port = listener.local_addr().unwrap().port();
            serve_health(listener);

            let mut backend = Backend::spawn_on_port(&f.exe, &f.paths, None, port).unwrap().wait_until_healthy().unwrap();
            assert_eq!(backend.port(), port);
            assert!(!backend.has_exited());
            // Drop sends SIGTERM; `sleep` exits and `wait` inside stop returns quickly.
            let started = Instant::now();
            drop(backend);
            assert!(started.elapsed() < SHUTDOWN_GRACE);
        }

        #[test]
        fn times_out_when_the_backend_never_answers() {
            let _lock = SERIAL.lock().unwrap_or_else(std::sync::PoisonError::into_inner);
            let f = Fixture::new("timeout", "exec sleep 30");
            let port = find_free_port().unwrap();
            let mut backend = Backend::spawn_on_port(&f.exe, &f.paths, None, port).unwrap();
            let err = backend.wait_for_health(Duration::from_millis(400)).unwrap_err();
            assert!(err.contains("did not become healthy"), "{err}");
        }
    }
}
