import XCTest
import WebKit

@MainActor
final class MainWindowControllerTests: XCTestCase {
    private var tempDir: URL!
    private var settingsService: SettingsService!
    private var windowManager: WindowManager!

    override func setUp() {
        super.setUp()
        tempDir = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        try? FileManager.default.createDirectory(at: tempDir, withIntermediateDirectories: true)
        settingsService = SettingsService(settingsFile: tempDir.appendingPathComponent("settings.json"))
        let logger = DailyFileLogger(logsDirectory: tempDir)
        windowManager = WindowManager(
            settingsService: settingsService,
            routePersistenceService: RoutePersistenceService(settingsService: settingsService),
            navigationService: NavigationService(settings: settingsService),
            fileDownloadService: FileDownloadService(fileLogger: logger, tempFolder: tempDir),
            fileLogger: logger
        )
    }

    override func tearDown() {
        try? FileManager.default.removeItem(at: tempDir)
        super.tearDown()
    }

    private func makeController(language: String = "") -> MainWindowController {
        let options = MainWindowOptions(
            index: 0,
            // Nothing listens here; the tests only inspect the window and webview configuration.
            startUrl: "http://127.0.0.1:1/",
            baseUrl: "http://127.0.0.1:1",
            mode: .local,
            geometry: nil,
            navigationService: NavigationService(settings: settingsService),
            routePersistenceService: RoutePersistenceService(settingsService: settingsService),
            fileDownloadService: FileDownloadService(
                fileLogger: DailyFileLogger(logsDirectory: tempDir), tempFolder: tempDir),
            windowManager: windowManager,
            fileLogger: DailyFileLogger(logsDirectory: tempDir),
            language: language
        )
        return MainWindowController(options: options)
    }

    private func webView(of controller: MainWindowController) throws -> WKWebView {
        try XCTUnwrap(controller.window?.contentView?.subviews.compactMap { $0 as? WKWebView }.first)
    }

    private func userScripts(language: String) throws -> [String] {
        let controller = makeController(language: language)
        return try webView(of: controller).configuration.userContentController.userScripts.map(\.source)
    }

    func testChosenLanguageIsInjectedIntoWebView() throws {
        let scripts = try userScripts(language: "nl")
        XCTAssertTrue(scripts.contains { $0.contains("var lang = 'nl'") })
    }

    func testSystemLanguageInjectsNothing() throws {
        let scripts = try userScripts(language: "")
        XCTAssertFalse(scripts.contains { $0.contains("navigator") || $0.contains("Navigator.prototype") })
    }

    // MARK: - Zoom

    func testZoomInOutAndReset() throws {
        let controller = makeController()
        let view = try webView(of: controller)
        controller.zoomIn()
        XCTAssertGreaterThan(view.pageZoom, 1.0)
        controller.actualSize()
        XCTAssertEqual(view.pageZoom, 1.0)
        controller.zoomOut()
        XCTAssertLessThan(view.pageZoom, 1.0)
    }

    func testZoomIsClamped() throws {
        let controller = makeController()
        let view = try webView(of: controller)
        for _ in 0..<100 { controller.zoomIn() }
        XCTAssertLessThanOrEqual(view.pageZoom, 5.0)
        for _ in 0..<200 { controller.zoomOut() }
        XCTAssertGreaterThanOrEqual(view.pageZoom, 0.25)
    }

    // MARK: - MainWindowView

    func testWindowGeometryIsExposed() {
        let controller = makeController()
        XCTAssertNotNil(controller.windowFrame)
        XCTAssertFalse(controller.windowIsZoomed)
    }

    func testWindowWillCloseRemovesControllerFromManager() {
        let controller = makeController()
        // Keeps the app alive: the manager terminates the app when its last window is removed.
        windowManager.closeAll()
        controller.windowWillClose(Notification(name: NSWindow.willCloseNotification))
        XCTAssertFalse(windowManager.allWindows().contains { $0 === controller })
    }
}
