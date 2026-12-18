use std::io;
use std::net::TcpListener;

/// Asks the OS for a free TCP port by binding port 0 and releasing it again.
/// There is a small race before the backend binds it; the Windows and macOS apps accept the same.
pub fn find_free_port() -> io::Result<u16> {
    let listener = TcpListener::bind(("127.0.0.1", 0))?;
    Ok(listener.local_addr()?.port())
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn returns_a_usable_port() {
        let port = find_free_port().unwrap();
        assert!(port > 0);
        // The port must be bindable right after it was returned.
        TcpListener::bind(("127.0.0.1", port)).unwrap();
    }
}
