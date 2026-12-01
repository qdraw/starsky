// Generates Strings.resx (English) and Strings.nl.resx (Dutch) from one table, so both always
// have the same keys. Edit the table, then: node Resources/build-strings.js
const fs = require("node:fs");
const path = require("node:path");

const S = {
  "Menu.File.Title": ["_File", "_Bestand"],
  "Menu.File.NewWindow": ["_New Window", "_Nieuw venster"],
  "Menu.File.ReloadAll": ["_Reload All", "_Alles herladen"],
  "Menu.File.EditFile": ["_Edit File in Editor", "Bestand _bewerken in editor"],
  "Menu.Edit.Title": ["_Edit", "Be_werken"],
  "Menu.Edit.Undo": ["_Undo", "_Ongedaan maken"],
  "Menu.Edit.Redo": ["_Redo", "Opnie_uw"],
  "Menu.Edit.Cut": ["Cu_t", "_Knippen"],
  "Menu.Edit.Copy": ["_Copy", "Kopië_ren"],
  "Menu.Edit.Paste": ["_Paste", "_Plakken"],
  "Menu.Edit.SelectAll": ["Select _All", "Alles _selecteren"],
  "Menu.Settings.Title": ["_Settings", "_Instellingen"],
  "Menu.Settings.Connection": ["_Connection Settings…", "_Verbindingsinstellingen…"],
  "Menu.Settings.Application": ["_Application Settings", "_Toepassingsinstellingen"],
  "Menu.Settings.MountWatcher": ["_Mount Watcher", "_MountWatcher"],
  "Menu.View.Title": ["_View", "_Weergave"],
  "Menu.View.ActualSize": ["Actual _Size", "_Werkelijke grootte"],
  "Menu.View.ZoomIn": ["Zoom _In", "_Inzoomen"],
  "Menu.View.ZoomOut": ["Zoom _Out", "_Uitzoomen"],
  "Menu.View.DevTools": ["_Developer Tools", "_Ontwikkelaarshulpmiddelen"],
  "Menu.View.OpenInBrowser": ["_Open in Browser", "Openen in _browser"],
  "Menu.View.FullScreen": ["Toggle Full _Screen", "_Schermvullende weergave"],
  "Menu.Help.Title": ["_Help", "_Help"],
  "Menu.Help.CheckUpdates": ["_Check for Updates…", "_Controleer op updates…"],
  "Menu.Help.Documentation": ["_Documentation", "_Documentatie"],
  "Menu.Help.Releases": ["_Release Overview", "_Versieoverzicht"],
  "Menu.Help.About": ["_About Starsky…", "_Over Starsky…"],
  "Accessibility.WebView": ["Starsky web content", "Starsky-webinhoud"],
  "MountWatcher.Title": ["Mount Watcher", "MountWatcher"],
  "MountWatcher.Status": ["Status: {0}", "Status: {0}"],
  "MountWatcher.Status.Running": ["Running", "Actief"],
  "MountWatcher.Status.Stopped": ["Stopped", "Niet actief"],
  "MountWatcher.Status.NotInstalled": ["Not installed", "Niet geïnstalleerd"],
  "MountWatcher.Status.Unknown": ["Unknown", "Onbekend"],
  "MountWatcher.Disable": ["Disable _Mount Watcher", "MountWatcher _uitschakelen"],
  "MountWatcher.Enable": ["Enable _Mount Watcher (requires admin)", "MountWatcher _inschakelen (beheerder vereist)"],
  "MountWatcher.DisableFailed": ["Failed to disable Mount Watcher.", "MountWatcher kon niet worden uitgeschakeld."],
  "MountWatcher.EnableFailed": [
    "Failed to enable Mount Watcher.\n\nEnsure the starskymountwatchercli.exe binary is present and that you approved the administrator prompt.",
    "MountWatcher kon niet worden ingeschakeld.\n\nControleer of starskymountwatchercli.exe aanwezig is en of je het beheerdersverzoek hebt goedgekeurd."
  ],
  "Error.WebViewInit": ["Failed to initialize WebView2:\n{0}", "WebView2 kon niet worden gestart:\n{0}"],
  "Error.OpenFile": ["Failed to open file:\n{0}", "Bestand openen mislukt:\n{0}"],
  "Error.NoFile": ["No file selected.", "Geen bestand geselecteerd."],
  "Error.NoFileParameter": ["No file selected (no 'f' parameter in URL).", "Geen bestand geselecteerd (geen 'f'-parameter in de URL)."],
  "Error.WindowTitle": ["Starsky — Error", "Starsky — Fout"],
  "Help.UpdateCheckTitle": ["Check for Updates", "Controleer op updates"],
  "Help.UpToDate": ["You are running the latest version.", "Je gebruikt de nieuwste versie."],
  "Update.WindowTitle": ["Starsky — Update Available", "Starsky — Update beschikbaar"],
  "Update.Headline": ["A newer version of Starsky is available.", "Er is een nieuwe versie van Starsky beschikbaar."],
  "Update.ActionInstall": ["Update Now", "Nu bijwerken"],
  "Update.ActionRelease": ["Go to Release", "Naar de release"],
  "Update.DescriptionInstall": [
    "Click 'Update Now' to download and install the latest version. The app will restart automatically.",
    "Klik op 'Nu bijwerken' om de nieuwste versie te downloaden en te installeren. De app wordt automatisch herstart."
  ],
  "Update.DescriptionRelease": [
    "Click 'Go to Release' to open the GitHub release page and download the installer manually.",
    "Klik op 'Naar de release' om de GitHub-releasepagina te openen en het installatieprogramma handmatig te downloaden."
  ],
  "Update.ErrorTitle": ["Update Error", "Updatefout"],
  "Update.Failed": ["Update failed: {0}", "Bijwerken mislukt: {0}"],
  "Common.Close": ["Close", "Sluiten"],
  "Common.Ok": ["OK", "OK"],
  "Settings.WindowTitle": ["Starsky — Connection Settings", "Starsky — Verbindingsinstellingen"],
  "Settings.RuntimeMode": ["Runtime Mode", "Werkmodus"],
  "Settings.Local": ["Local (bundled backend)", "Lokaal (meegeleverde backend)"],
  "Settings.Remote": ["Remote (connect to server)", "Extern (verbind met server)"],
  "Settings.ServerUrl": ["Server URL", "Server-URL"],
  "Settings.SaveUrl": ["Save URL", "URL opslaan"],
  "Settings.UpdateOnStartup": ["Check for updates on startup", "Controleer bij het opstarten op updates"],
  "Settings.PreRelease": ["Include pre-release builds", "Inclusief pre-releaseversies"],
  "Settings.Language": ["Language", "Taal"],
  "Settings.LanguageSystem": ["System default", "Systeemstandaard"],
  "Settings.LanguageTitle": ["Language", "Taal"],
  "Settings.LanguageRestart": ["Restart Starsky to apply the new language everywhere.", "Herstart Starsky om de nieuwe taal overal toe te passen."],
  "Settings.CheckNow": ["Check now", "Nu controleren"],
  "Settings.Checking": ["Checking…", "Controleren…"],
  "Settings.Validating": ["Validating…", "Valideren…"],
  "Settings.Saved": ["Setting is saved", "Instelling is opgeslagen"],
  "Settings.ValidationFailed": ["FAIL setting is not valid and NOT saved — {0}", "MISLUKT: instelling is ongeldig en NIET opgeslagen — {0}"],
  "Settings.UpToDateTitle": ["Starsky", "Starsky"],
  "Settings.UpToDate": ["You're up to date.", "Je hebt de nieuwste versie."],
  "About.WindowTitle": ["About Starsky", "Over Starsky"],
  "About.Version": ["Version {0}", "Versie {0}"],
  "Splash.Starting": ["Starting…", "Opstarten…"],
  "Splash.StartingBackend": ["Starting backend…", "Backend starten…"],
  "Splash.WaitingForBackend": ["Waiting for backend…", "Wachten op backend…"],
  "Splash.CheckingVersion": ["Checking version…", "Versie controleren…"],
  "Splash.OpeningWindows": ["Opening Starsky…", "Starsky openen…"],
  "Splash.ClickToDismiss": ["Click to dismiss", "Klik om te sluiten"],
  "Startup.NoRemoteUrl": [
    "No remote server URL configured.\nOpen Settings → Connection Settings to set one.",
    "Er is geen externe server-URL ingesteld.\nOpen Instellingen → Verbindingsinstellingen om er een in te stellen."
  ],
  "Startup.Failed": ["Startup failed:\n{0}", "Opstarten mislukt:\n{0}"]
};

const esc = (s) => s.replaceAll("&", "&amp;").replaceAll("<", "&lt;").replaceAll(">", "&gt;");
const header = `<?xml version="1.0" encoding="utf-8"?>
<root>
  <xsd:schema id="root" xmlns="" xmlns:xsd="http://www.w3.org/2001/XMLSchema" xmlns:msdata="urn:schemas-microsoft-com:xml-msdata">
    <xsd:import namespace="http://www.w3.org/XML/1998/namespace" />
    <xsd:element name="root" msdata:IsDataSet="true">
      <xsd:complexType>
        <xsd:choice maxOccurs="unbounded">
          <xsd:element name="data">
            <xsd:complexType>
              <xsd:sequence>
                <xsd:element name="value" type="xsd:string" minOccurs="0" msdata:Ordinal="1" />
                <xsd:element name="comment" type="xsd:string" minOccurs="0" msdata:Ordinal="2" />
              </xsd:sequence>
              <xsd:attribute name="name" type="xsd:string" use="required" msdata:Ordinal="1" />
              <xsd:attribute name="type" type="xsd:string" msdata:Ordinal="3" />
              <xsd:attribute name="mimetype" type="xsd:string" msdata:Ordinal="4" />
              <xsd:attribute ref="xml:space" />
            </xsd:complexType>
          </xsd:element>
        </xsd:choice>
      </xsd:complexType>
    </xsd:element>
  </xsd:schema>
  <resheader name="resmimetype"><value>text/microsoft-resx</value></resheader>
  <resheader name="version"><value>2.0</value></resheader>
  <resheader name="reader"><value>System.Resources.ResXResourceReader, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value></resheader>
  <resheader name="writer"><value>System.Resources.ResXResourceWriter, System.Windows.Forms, Version=4.0.0.0, Culture=neutral, PublicKeyToken=b77a5c561934e089</value></resheader>
`;

[["Strings.resx", 0], ["Strings.nl.resx", 1]].forEach(([file, index]) => {
  let out = header;
  for (const [key, value] of Object.entries(S)) {
    out += `  <data name="${key}" xml:space="preserve"><value>${esc(value[index])}</value></data>\n`;
  }
  fs.writeFileSync(path.join(__dirname, file), out + "</root>\n");
});
console.log(`${Object.keys(S).length} keys`);
