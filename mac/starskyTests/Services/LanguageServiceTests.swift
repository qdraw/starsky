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
}
