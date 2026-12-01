import XCTest
import AppKit

@MainActor
final class SettingsWindowControllerTests: XCTestCase {
    private var tempDir: URL!
    private var settingsService: SettingsService!
    private var windowManager: RecordingWindowManager!

    override func setUp() {
        super.setUp()
        tempDir = FileManager.default.temporaryDirectory.appendingPathComponent(UUID().uuidString)
        try? FileManager.default.createDirectory(at: tempDir, withIntermediateDirectories: true)
        settingsService = SettingsService(settingsFile: tempDir.appendingPathComponent("settings.json"))
        settingsService.load()
        windowManager = RecordingWindowManager()
    }

    override func tearDown() {
        try? FileManager.default.removeItem(at: tempDir)
        super.tearDown()
    }

    private func makeController() -> SettingsWindowController {
        SettingsWindowController(
            settingsService: settingsService,
            remoteUrlValidator: RemoteUrlValidator(session: FakeURLProtocol.makeSession()),
            windowManager: windowManager
        )
    }

    private func languagePopUp(in controller: SettingsWindowController) throws -> NSPopUpButton {
        try XCTUnwrap(controller.window?.contentView?.subviews.compactMap { $0 as? NSPopUpButton }.first)
    }

    func testLanguagePopUpListsSystemAndSupportedLanguages() throws {
        let popUp = try languagePopUp(in: makeController())
        let codes = popUp.itemArray.compactMap { $0.representedObject as? String }
        XCTAssertEqual(codes, [""] + LanguageService.supported.map(\.code))
    }

    func testLanguagePopUpDefaultsToSystem() throws {
        let popUp = try languagePopUp(in: makeController())
        XCTAssertEqual(popUp.indexOfSelectedItem, 0)
    }

    func testLanguagePopUpPreselectsSavedLanguage() throws {
        var settings = settingsService.current
        settings.language = "nl"
        settingsService.save(settings)

        let popUp = try languagePopUp(in: makeController())
        XCTAssertEqual(popUp.selectedItem?.representedObject as? String, "nl")
    }

    func testSelectingLanguageSavesItAndReopensWindows() throws {
        // NSControl.target is weak, so the controller must stay alive for the action to fire.
        let controller = makeController()
        let popUp = try languagePopUp(in: controller)
        popUp.selectItem(at: 2)
        XCTAssertTrue(NSApp.sendAction(try XCTUnwrap(popUp.action), to: popUp.target, from: popUp))

        XCTAssertEqual(settingsService.current.language, "nl")
        XCTAssertTrue(windowManager.reopenAllCalled)
    }
}

@MainActor
private final class RecordingWindowManager: WindowManagerProtocol {
    var reopenAllCalled = false
    func openMainWindow(route: String?) {
        // Not part of these scenarios; required by the protocol.
        _ = route
    }
    func reopenAll() { reopenAllCalled = true }
}
