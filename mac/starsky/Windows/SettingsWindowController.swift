import AppKit

class SettingsWindowController: NSWindowController {
    private let remoteUrlPlaceholder: String

    var onSwitchToLocal: (() -> Void)? {
        didSet { presenter.onSwitchToLocal = onSwitchToLocal }
    }
    var onSwitchToRemote: (() -> Void)? {
        didSet { presenter.onSwitchToRemote = onSwitchToRemote }
    }
    var onCheckForUpdatesNow: (() -> Void)?

    private let presenter: SettingsPresenter
    private var localRadio: NSButton!
    private var remoteRadio: NSButton!
    private var urlField: NSTextField!
    private var saveUrlButton: NSButton!
    private var updateCheckBox: NSButton!
    private var checkNowButton: NSButton!
    private var preReleaseCheckBox: NSButton!
    private var statusLabel: NSTextField!
    private var languagePopUp: NSPopUpButton!

    init(
        settingsService: SettingsService,
        remoteUrlValidator: RemoteUrlValidator,
        windowManager: WindowManagerProtocol,
        remoteUrlPlaceholder: String = "https://your-starsky-server.com"
    ) {
        self.remoteUrlPlaceholder = remoteUrlPlaceholder
        presenter = SettingsPresenter(
            settingsService: settingsService,
            remoteUrlValidator: remoteUrlValidator,
            windowManager: windowManager
        )
        let window = NSWindow(
            contentRect: NSRect(x: 0, y: 0, width: 380, height: 450),
            styleMask: [.titled, .closable],
            backing: .buffered,
            defer: false
        )
        window.title = "Connection Settings"
        window.isReleasedWhenClosed = false
        super.init(window: window)
        presenter.view = self
        setupContent()
        loadCurrentSettings()
    }

    required init?(coder _: NSCoder) { fatalError("init(coder:) not supported") }

    // MARK: - Setup

    private func setupContent() {
        guard let contentView = window?.contentView else { return }
        contentView.wantsLayer = true

        let modeLabel = NSTextField(labelWithString: "Connection Mode")
        modeLabel.font = NSFont.boldSystemFont(ofSize: 12)
        modeLabel.translatesAutoresizingMaskIntoConstraints = false

        localRadio = NSButton(radioButtonWithTitle: "Local (bundled backend)", target: self, action: #selector(modeChanged(_:)))
        localRadio.tag = 0
        localRadio.translatesAutoresizingMaskIntoConstraints = false

        remoteRadio = NSButton(radioButtonWithTitle: "Remote (connect to server)", target: self, action: #selector(modeChanged(_:)))
        remoteRadio.tag = 1
        remoteRadio.translatesAutoresizingMaskIntoConstraints = false

        let urlLabel = NSTextField(labelWithString: "Server URL:")
        urlLabel.translatesAutoresizingMaskIntoConstraints = false

        urlField = NSTextField()
        urlField.placeholderString = remoteUrlPlaceholder
        urlField.translatesAutoresizingMaskIntoConstraints = false

        saveUrlButton = NSButton(title: "Save URL", target: self, action: #selector(saveUrl))
        saveUrlButton.translatesAutoresizingMaskIntoConstraints = false

        statusLabel = NSTextField(labelWithString: "")
        statusLabel.font = NSFont.systemFont(ofSize: 11)
        statusLabel.translatesAutoresizingMaskIntoConstraints = false

        updateCheckBox = NSButton(checkboxWithTitle: "Check for updates on startup", target: self, action: #selector(updateCheckChanged))
        updateCheckBox.translatesAutoresizingMaskIntoConstraints = false

        checkNowButton = NSButton(
            title: NSLocalizedString("settings.updateCheck.checkNow", comment: ""),
            target: self,
            action: #selector(checkNowTapped)
        )
        checkNowButton.translatesAutoresizingMaskIntoConstraints = false

        preReleaseCheckBox = NSButton(
            checkboxWithTitle: NSLocalizedString("settings.updateCheck.preRelease", comment: ""),
            target: self,
            action: #selector(preReleaseChanged)
        )
        preReleaseCheckBox.translatesAutoresizingMaskIntoConstraints = false

        let languageLabel = NSTextField(labelWithString: NSLocalizedString("settings.language.label", comment: ""))
        languageLabel.translatesAutoresizingMaskIntoConstraints = false

        languagePopUp = NSPopUpButton(frame: .zero, pullsDown: false)
        languagePopUp.addItem(withTitle: NSLocalizedString("settings.language.system", comment: ""))
        languagePopUp.lastItem?.representedObject = ""
        for option in LanguageService.supported {
            languagePopUp.addItem(withTitle: option.displayName)
            languagePopUp.lastItem?.representedObject = option.code
        }
        languagePopUp.target = self
        languagePopUp.action = #selector(languageChanged)
        languagePopUp.translatesAutoresizingMaskIntoConstraints = false

        for view in [languageLabel, languagePopUp!, modeLabel, localRadio!, remoteRadio!, urlLabel, urlField!, saveUrlButton!,
                     statusLabel!, updateCheckBox!, checkNowButton!, preReleaseCheckBox!] as [NSView] {
            contentView.addSubview(view)
        }

        NSLayoutConstraint.activate([
            modeLabel.topAnchor.constraint(equalTo: contentView.topAnchor, constant: 24),
            modeLabel.leadingAnchor.constraint(equalTo: contentView.leadingAnchor, constant: 20),

            localRadio.topAnchor.constraint(equalTo: modeLabel.bottomAnchor, constant: 12),
            localRadio.leadingAnchor.constraint(equalTo: contentView.leadingAnchor, constant: 20),

            remoteRadio.topAnchor.constraint(equalTo: localRadio.bottomAnchor, constant: 8),
            remoteRadio.leadingAnchor.constraint(equalTo: contentView.leadingAnchor, constant: 20),

            urlLabel.topAnchor.constraint(equalTo: remoteRadio.bottomAnchor, constant: 20),
            urlLabel.leadingAnchor.constraint(equalTo: contentView.leadingAnchor, constant: 20),

            urlField.topAnchor.constraint(equalTo: urlLabel.bottomAnchor, constant: 6),
            urlField.leadingAnchor.constraint(equalTo: contentView.leadingAnchor, constant: 20),
            urlField.trailingAnchor.constraint(equalTo: contentView.trailingAnchor, constant: -20),

            saveUrlButton.topAnchor.constraint(equalTo: urlField.bottomAnchor, constant: 10),
            saveUrlButton.trailingAnchor.constraint(equalTo: contentView.trailingAnchor, constant: -20),

            statusLabel.topAnchor.constraint(equalTo: saveUrlButton.bottomAnchor, constant: 8),
            statusLabel.leadingAnchor.constraint(equalTo: contentView.leadingAnchor, constant: 20),
            statusLabel.trailingAnchor.constraint(equalTo: contentView.trailingAnchor, constant: -20),

            languageLabel.topAnchor.constraint(equalTo: statusLabel.bottomAnchor, constant: 16),
            languageLabel.leadingAnchor.constraint(equalTo: contentView.leadingAnchor, constant: 20),

            languagePopUp.centerYAnchor.constraint(equalTo: languageLabel.centerYAnchor),
            languagePopUp.trailingAnchor.constraint(equalTo: contentView.trailingAnchor, constant: -20),

            updateCheckBox.bottomAnchor.constraint(equalTo: preReleaseCheckBox.topAnchor, constant: -8),
            updateCheckBox.leadingAnchor.constraint(equalTo: contentView.leadingAnchor, constant: 20),

            checkNowButton.centerYAnchor.constraint(equalTo: updateCheckBox.centerYAnchor),
            checkNowButton.trailingAnchor.constraint(equalTo: contentView.trailingAnchor, constant: -20),

            preReleaseCheckBox.bottomAnchor.constraint(equalTo: contentView.bottomAnchor, constant: -20),
            preReleaseCheckBox.leadingAnchor.constraint(equalTo: contentView.leadingAnchor, constant: 36)
        ])
    }

    private func loadCurrentSettings() {
        let settings = presenter.currentSettings
        localRadio.state = settings.mode == .local ? .on : .off
        remoteRadio.state = settings.mode == .remote ? .on : .off
        urlField.stringValue = settings.remoteBaseUrl
        updateCheckBox.state = settings.updateCheckEnabled ? .on : .off
        preReleaseCheckBox.state = settings.preReleaseEnabled ? .on : .off
        let index = languagePopUp.itemArray.firstIndex { ($0.representedObject as? String) == settings.language } ?? 0
        languagePopUp.selectItem(at: index)
        let isRemote = settings.mode == .remote
        urlField.isEnabled = isRemote
        saveUrlButton.isEnabled = isRemote
    }

    // MARK: - Actions

    @objc private func modeChanged(_ sender: NSButton) {
        let mode: RuntimeMode = sender.tag == 0 ? .local : .remote
        presenter.modeChanged(to: mode)
        localRadio.state = mode == .local ? .on : .off
        remoteRadio.state = mode == .remote ? .on : .off
    }

    @objc private func saveUrl() {
        Task { await presenter.saveUrl(urlField.stringValue) }
    }

    @objc private func updateCheckChanged() {
        presenter.updateCheckChanged(enabled: updateCheckBox.state == .on)
    }

    @objc private func checkNowTapped() {
        onCheckForUpdatesNow?()
    }

    @objc private func languageChanged() {
        presenter.languageChanged(to: languagePopUp.selectedItem?.representedObject as? String ?? "")
    }

    @objc private func preReleaseChanged() {
        presenter.preReleaseChanged(enabled: preReleaseCheckBox.state == .on)
    }
}

// MARK: - SettingsView

extension SettingsWindowController: SettingsView {
    func setValidating() {
        statusLabel.stringValue = "Validating…"
        statusLabel.textColor = .labelColor
    }

    func setResult(success: Bool, message: String) {
        statusLabel.stringValue = message
        statusLabel.textColor = success ? .systemGreen : .systemRed
    }

    func setUrlFieldEnabled(_ enabled: Bool) {
        urlField.isEnabled = enabled
    }

    func setSaveEnabled(_ enabled: Bool) {
        saveUrlButton.isEnabled = enabled
    }
}
