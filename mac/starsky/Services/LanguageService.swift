import Foundation

struct LanguageOption: Equatable {
    /// Language code stored in settings; empty means "follow macOS".
    let code: String
    /// Languages are named in themselves so they stay findable.
    let displayName: String
}

/// Resolves the language handed to the web UI. The React client picks its language
/// from `navigator.language`, which WKWebView ties to the system and offers no API to change.
enum LanguageService {
    static let supported: [LanguageOption] = [
        LanguageOption(code: "en", displayName: "English"),
        LanguageOption(code: "nl", displayName: "Nederlands")
    ]

    /// An empty or unsupported code follows the macOS preferred language (nil = leave the webview untouched).
    static func resolve(_ code: String) -> String? {
        let lowered = code.lowercased()
        return supported.first { $0.code == lowered }?.code
    }

    /// Document-start script that makes the page report the chosen language.
    /// Returns nil when the user follows the system language.
    static func webViewScript(for code: String) -> String? {
        guard let language = resolve(code) else { return nil }
        return """
            (function() {
                var lang = '\(language)';
                Object.defineProperty(Navigator.prototype, 'language', { get: function() { return lang; }, configurable: true });
                Object.defineProperty(Navigator.prototype, 'languages', { get: function() { return Object.freeze([lang]); }, configurable: true });
            })();
            """
    }

    static func acceptLanguageHeader(for code: String) -> String? {
        resolve(code)
    }
}
