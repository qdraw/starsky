import XCTest

final class LanguageServiceTests: XCTestCase {
    func testResolveSupportedCodeIsCaseInsensitive() {
        XCTAssertEqual(LanguageService.resolve("NL"), "nl")
        XCTAssertEqual(LanguageService.resolve("en"), "en")
    }

    func testResolveEmptyOrUnsupportedFollowsSystem() {
        XCTAssertNil(LanguageService.resolve(""))
        XCTAssertNil(LanguageService.resolve("de"))
    }

    func testWebViewScriptOverridesNavigatorLanguage() throws {
        let script = try XCTUnwrap(LanguageService.webViewScript(for: "nl"))
        XCTAssertTrue(script.contains("var lang = 'nl'"))
        XCTAssertTrue(script.contains("'language'"))
        XCTAssertTrue(script.contains("'languages'"))
    }

    func testWebViewScriptIsNilForSystemLanguage() {
        XCTAssertNil(LanguageService.webViewScript(for: ""))
        XCTAssertNil(LanguageService.acceptLanguageHeader(for: ""))
    }

    func testAcceptLanguageHeaderUsesResolvedCode() {
        XCTAssertEqual(LanguageService.acceptLanguageHeader(for: "NL"), "nl")
        XCTAssertEqual(LanguageService.acceptLanguageHeader(for: "en"), "en")
        XCTAssertNil(LanguageService.acceptLanguageHeader(for: "fr"))
    }

    func testWebViewScriptIsNilForUnsupportedLanguage() {
        XCTAssertNil(LanguageService.webViewScript(for: "fr"))
    }

    func testSupportedLanguagesAreNamedInThemselves() {
        XCTAssertEqual(LanguageService.supported.map(\.code), ["en", "nl"])
        XCTAssertEqual(LanguageService.supported.last?.displayName, "Nederlands")
    }
}
