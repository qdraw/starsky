import XCTest


final class DesktopSettingsTests: XCTestCase {
    private static let exampleUrl = "https://example.com"

    func testDefaultValues() {
        let settings = DesktopSettings()
        XCTAssertEqual(settings.mode, .local)
        XCTAssertEqual(settings.remoteBaseUrl, "")
        XCTAssertTrue(settings.updateCheckEnabled)
        XCTAssertFalse(settings.preReleaseEnabled)
        XCTAssertNil(settings.lastUpdateWarningShown)
        XCTAssertTrue(settings.windows.isEmpty)
        XCTAssertFalse(settings.mountWatcherEnabled)
        XCTAssertEqual(settings.language, "")
    }

    func testJsonRoundTrip() throws {
        var settings = DesktopSettings()
        settings.mode = .remote
        settings.remoteBaseUrl = Self.exampleUrl
        settings.updateCheckEnabled = false
        settings.preReleaseEnabled = true
        settings.lastUpdateWarningShown = Date(timeIntervalSince1970: 0)
        settings.windows = [SavedWindowState(route: "?f=/photos", x: 50, y: 60, width: 800, height: 600, isMaximized: true)]

        let encoder = JSONEncoder()
        encoder.dateEncodingStrategy = .iso8601
        let data = try encoder.encode(settings)

        let decoder = JSONDecoder()
        decoder.dateDecodingStrategy = .iso8601
        let decoded = try decoder.decode(DesktopSettings.self, from: data)

        XCTAssertEqual(decoded.mode, .remote)
        XCTAssertEqual(decoded.remoteBaseUrl, Self.exampleUrl)
        XCTAssertFalse(decoded.updateCheckEnabled)
        XCTAssertTrue(decoded.preReleaseEnabled)
        XCTAssertNotNil(decoded.lastUpdateWarningShown)
        XCTAssertEqual(decoded.windows.count, 1)
        XCTAssertEqual(decoded.windows[0].route, "?f=/photos")
        XCTAssertTrue(decoded.windows[0].isMaximized)
    }

    func testPreReleaseEnabledDefaultsToFalseWhenMissingFromJson() throws {
        let json = """
        {"mode":0,"remoteBaseUrl":"","updateCheckEnabled":true,"windows":[]}
        """
        let decoder = JSONDecoder()
        let decoded = try decoder.decode(DesktopSettings.self, from: json.data(using: .utf8)!)
        XCTAssertFalse(decoded.preReleaseEnabled)
    }

    func testMountWatcherEnabledDefaultsToFalseWhenMissingFromJson() throws {
        let json = """
        {"mode":0,"remoteBaseUrl":"","updateCheckEnabled":true,"windows":[]}
        """
        let decoder = JSONDecoder()
        let decoded = try decoder.decode(DesktopSettings.self, from: json.data(using: .utf8)!)
        XCTAssertFalse(decoded.mountWatcherEnabled)
    }

    func testMountWatcherEnabledRoundTrips() throws {
        var settings = DesktopSettings()
        settings.mountWatcherEnabled = true

        let encoder = JSONEncoder()
        encoder.dateEncodingStrategy = .iso8601
        let data = try encoder.encode(settings)

        let decoder = JSONDecoder()
        decoder.dateDecodingStrategy = .iso8601
        let decoded = try decoder.decode(DesktopSettings.self, from: data)
        XCTAssertTrue(decoded.mountWatcherEnabled)
    }

    func testDecodeWithoutLanguageKeyDefaultsToSystem() throws {
        let json = """
        {"mode":0,"remoteBaseUrl":"","updateCheckEnabled":true,"windows":[]}
        """
        let settings = try JSONDecoder().decode(DesktopSettings.self, from: Data(json.utf8))
        XCTAssertEqual(settings.language, "")
    }
}
