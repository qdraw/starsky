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

    // MARK: - Other controls

    private func control<T: NSView>(_ type: T.Type, in controller: SettingsWindowController, where match: (T) -> Bool = { _ in true }) throws -> T {
        try XCTUnwrap(controller.window?.contentView?.subviews.compactMap { $0 as? T }.first(where: match))
    }

    private func click(_ button: NSButton) {
        XCTAssertTrue(NSApp.sendAction(button.action!, to: button.target, from: button))
    }

    func testSelectingRemoteModeSavesItAndFiresCallback() throws {
        let controller = makeController()
        var switched = false
        controller.onSwitchToRemote = { switched = true }
        let remote = try control(NSButton.self, in: controller) { $0.tag == 1 && $0.action != nil }
        click(remote)

        XCTAssertEqual(settingsService.current.mode, .remote)
        XCTAssertTrue(switched)
        XCTAssertEqual(remote.state, .on)
    }

    func testSelectingLocalModeFiresCallbackWhenWasRemote() throws {
        var settings = settingsService.current
        settings.mode = .remote
        settingsService.save(settings)
        let controller = makeController()
        var switched = false
        controller.onSwitchToLocal = { switched = true }
        click(try control(NSButton.self, in: controller) { $0.tag == 0 && $0.action != nil })

        XCTAssertEqual(settingsService.current.mode, .local)
        XCTAssertTrue(switched)
    }

    func testCheckboxesPersistSettings() throws {
        let controller = makeController()
        let updateBox = try control(NSButton.self, in: controller) { $0.title == "Check for updates on startup" }
        let preReleaseBox = try control(NSButton.self, in: controller) {
            $0.title == NSLocalizedString("settings.updateCheck.preRelease", comment: "")
        }

        updateBox.state = .off
        click(updateBox)
        XCTAssertFalse(settingsService.current.updateCheckEnabled)

        preReleaseBox.state = .on
        click(preReleaseBox)
        XCTAssertTrue(settingsService.current.preReleaseEnabled)
    }

    func testCheckNowButtonInvokesCallback() throws {
        let controller = makeController()
        var invoked = false
        controller.onCheckForUpdatesNow = { invoked = true }
        click(try control(NSButton.self, in: controller) {
            $0.title == NSLocalizedString("settings.updateCheck.checkNow", comment: "")
        })
        XCTAssertTrue(invoked)
    }

    func testViewCallbacksUpdateStatusAndEnabledState() throws {
        let controller = makeController()
        let status = try control(NSTextField.self, in: controller) { !$0.isEditable && $0.stringValue.isEmpty }

        controller.setValidating()
        XCTAssertEqual(status.stringValue, "Validating…")

        controller.setResult(success: false, message: "Nope")
        XCTAssertEqual(status.stringValue, "Nope")
        XCTAssertEqual(status.textColor, .systemRed)

        controller.setResult(success: true, message: "Saved")
        XCTAssertEqual(status.textColor, .systemGreen)

        controller.setUrlFieldEnabled(true)
        controller.setSaveEnabled(true)
        XCTAssertTrue(try control(NSTextField.self, in: controller) { $0.placeholderString != nil }.isEnabled)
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
