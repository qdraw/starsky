/// Minimal absolute http(s) URL, enough for origin checks; avoids a URL-parsing dependency.
#[derive(Debug, Clone, PartialEq, Eq)]
pub struct Url {
    pub scheme: String,
    pub host: String,
    port: Option<u16>,
    /// Path, query and fragment exactly as written (starts with `/`, `?` or `#`, or is empty).
    pub rest: String,
}

impl Url {
    pub fn parse(input: &str) -> Option<Self> {
        let (scheme, after) = input.trim().split_once("://")?;
        if scheme.is_empty() || !scheme.chars().all(|c| c.is_ascii_alphanumeric() || "+-.".contains(c)) {
            return None;
        }
        let end = after.find(['/', '?', '#']).unwrap_or(after.len());
        let (authority, rest) = after.split_at(end);
        // Credentials are never part of the origin.
        let authority = authority.rsplit('@').next().unwrap_or(authority);
        let (host, port) = split_host_port(authority)?;
        if host.is_empty() {
            return None;
        }
        Some(Self {
            scheme: scheme.to_ascii_lowercase(),
            host: host.to_ascii_lowercase(),
            port,
            rest: rest.to_string(),
        })
    }

    fn default_port(&self) -> Option<u16> {
        match self.scheme.as_str() {
            "http" => Some(80),
            "https" => Some(443),
            _ => None,
        }
    }

    pub fn port(&self) -> Option<u16> {
        self.port.or_else(|| self.default_port())
    }

    pub fn is_default_port(&self) -> bool {
        self.port.is_none() || self.port == self.default_port()
    }

    pub fn is_web_scheme(&self) -> bool {
        self.scheme == "http" || self.scheme == "https"
    }

    /// Path + query + fragment, with `/` for an empty path.
    pub fn path_and_query(&self) -> String {
        if self.rest.is_empty() {
            "/".to_string()
        } else {
            self.rest.clone()
        }
    }

    /// Value of the first query parameter called `name`, percent-decoded.
    pub fn query_param(&self, name: &str) -> Option<String> {
        let query = self.rest.split('#').next()?.split_once('?')?.1;
        query.split('&').find_map(|pair| {
            let (k, v) = pair.split_once('=').unwrap_or((pair, ""));
            (k == name).then(|| percent_decode(v))
        })
    }
}

fn split_host_port(authority: &str) -> Option<(&str, Option<u16>)> {
    // IPv6 literal: [::1]:8080
    if let Some(stripped) = authority.strip_prefix('[') {
        let (host, tail) = stripped.split_once(']')?;
        return match tail.strip_prefix(':') {
            Some(p) => Some((host, Some(p.parse().ok()?))),
            None if tail.is_empty() => Some((host, None)),
            None => None,
        };
    }
    match authority.rsplit_once(':') {
        Some((host, port)) => Some((host, Some(port.parse().ok()?))),
        None => Some((authority, None)),
    }
}

pub fn percent_decode(input: &str) -> String {
    let bytes = input.as_bytes();
    let mut out = Vec::with_capacity(bytes.len());
    let mut i = 0;
    while i < bytes.len() {
        match bytes[i] {
            b'+' => out.push(b' '),
            b'%' if i + 2 < bytes.len() => match (hex(bytes[i + 1]), hex(bytes[i + 2])) {
                (Some(h), Some(l)) => {
                    out.push(h * 16 + l);
                    i += 2;
                }
                _ => out.push(b'%'),
            },
            b => out.push(b),
        }
        i += 1;
    }
    String::from_utf8_lossy(&out).into_owned()
}

fn hex(b: u8) -> Option<u8> {
    (b as char).to_digit(16).map(|d| d as u8)
}

/// Encodes everything except unreserved characters, as needed for the `f=` API parameter.
pub fn percent_encode(input: &str) -> String {
    let mut out = String::with_capacity(input.len());
    for b in input.bytes() {
        if b.is_ascii_alphanumeric() || b"-._~".contains(&b) {
            out.push(b as char);
        } else {
            out.push_str(&format!("%{b:02X}"));
        }
    }
    out
}

#[cfg(test)]
mod tests {
    use super::*;

    #[test]
    fn parses_parts() {
        let u = Url::parse("HTTPS://User@Example.com:8443/a/b?f=/x#frag").unwrap();
        assert_eq!(u.scheme, "https");
        assert_eq!(u.host, "example.com");
        assert_eq!(u.port(), Some(8443));
        assert_eq!(u.rest, "/a/b?f=/x#frag");
    }

    #[test]
    fn default_ports_and_ipv6() {
        assert_eq!(Url::parse("http://h").unwrap().port(), Some(80));
        assert!(Url::parse("https://h:443").unwrap().is_default_port());
        let v6 = Url::parse("http://[::1]:4000/").unwrap();
        assert_eq!((v6.host.as_str(), v6.port()), ("::1", Some(4000)));
    }

    #[test]
    fn rejects_garbage() {
        for bad in ["", "example.com", "http://", "http://:80", "ht tp://h", "http://h:notaport"] {
            assert_eq!(Url::parse(bad), None, "{bad}");
        }
    }

    #[test]
    fn empty_path_becomes_slash() {
        assert_eq!(Url::parse("http://h").unwrap().path_and_query(), "/");
        assert_eq!(Url::parse("http://h?f=/").unwrap().path_and_query(), "?f=/");
    }

    #[test]
    fn reads_query_param_decoded() {
        let u = Url::parse("http://h/?f=%2Fa%20b%2Fc.jpg&x=1#f=no").unwrap();
        assert_eq!(u.query_param("f").as_deref(), Some("/a b/c.jpg"));
        assert_eq!(u.query_param("missing"), None);
    }

    #[test]
    fn percent_round_trip() {
        let original = "/Fotos/é & more.jpg";
        assert_eq!(percent_decode(&percent_encode(original)), original);
    }

    #[test]
    fn web_scheme_and_default_port_checks() {
        assert!(Url::parse("http://h").unwrap().is_web_scheme());
        assert!(Url::parse("https://h").unwrap().is_web_scheme());
        let custom = Url::parse("ftp://h").unwrap();
        assert!(!custom.is_web_scheme());
        assert_eq!(custom.port(), None);
        assert!(custom.is_default_port());
        assert!(!Url::parse("http://h:8080").unwrap().is_default_port());
        assert!(!Url::parse("http://h:443").unwrap().is_default_port());
    }

    #[test]
    fn keeps_a_non_empty_path_and_lowercases_scheme_and_host() {
        let u = Url::parse("  HTTP://Host/Path?Q=1  ").unwrap();
        assert_eq!(u.path_and_query(), "/Path?Q=1");
        assert_eq!((u.scheme.as_str(), u.host.as_str()), ("http", "host"));
    }

    #[test]
    fn ipv6_without_port_and_malformed_ipv6() {
        let v6 = Url::parse("http://[::1]/x").unwrap();
        assert_eq!((v6.host.as_str(), v6.port()), ("::1", Some(80)));
        assert_eq!(Url::parse("http://[::1"), None);
        assert_eq!(Url::parse("http://[::1]junk/"), None);
        assert_eq!(Url::parse("http://[::1]:bad/"), None);
    }

    #[test]
    fn query_param_without_value_and_without_query() {
        let u = Url::parse("http://h/?flag&a=1").unwrap();
        assert_eq!(u.query_param("flag").as_deref(), Some(""));
        assert_eq!(u.query_param("a").as_deref(), Some("1"));
        assert_eq!(Url::parse("http://h/path").unwrap().query_param("a"), None);
    }

    #[test]
    fn percent_decode_handles_plus_and_invalid_sequences() {
        assert_eq!(percent_decode("a+b"), "a b");
        assert_eq!(percent_decode("100%"), "100%");
        assert_eq!(percent_decode("%zz1"), "%zz1");
        assert_eq!(percent_decode("%4"), "%4");
        assert_eq!(percent_decode("%41%42"), "AB");
    }

    #[test]
    fn percent_encode_keeps_unreserved_characters() {
        assert_eq!(percent_encode("a-b_c.d~e"), "a-b_c.d~e");
        assert_eq!(percent_encode("a b/é"), "a%20b%2F%C3%A9");
    }
}
