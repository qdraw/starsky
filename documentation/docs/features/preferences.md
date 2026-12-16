---
description: "Starsky preferences: change your username and password, app settings, storage folder mappings, read-only folders, language and dark mode."
title: "Preferences, Language and Dark Mode in Starsky"
sidebar_label: "Preferences and appearance"
---

# Preferences and appearance

The **Preferences** page (`/preferences`) is where you change account and application settings in
the web interface. The active tab is kept in the address (`/preferences?tab=app`), so you can bookmark
a tab.

## Tabs

| Tab | What you can do |
|---|---|
| **Username** | Show the username and role of the account that is logged in |
| **Password** | Change the password of the current account, see [Account management](accountmanagement.md) |
| **App settings** | Change application-wide settings, see below |
| **Cloud imports** | See the status of the configured cloud import providers and start a sync, see [Cloud import](import/cloudimport.md) |

### App settings

Only **administrators** can change the app settings. The settings apply to the entire application
and are stored in the file that `AppSettingsPath` points to (see
[Configuration overwrite order](../getting-started/configuration/config-options.md#configuration-overwrite-order)).
This tab has:

- **Storage folder**: the main folder with your photos (`StorageFolder`)
- **Storage folder mappings**: link a virtual sub-path such as `/2024` to a physical folder on disk,
  see [Storage Folder Mappings](../getting-started/configuration/config-options.md#storage-folder-mappings-example).
  Paths that point to a restricted system directory are rejected.
- **Read-only folders**: folders that can never be edited (`ReadOnlyFolders`). After a change
  you need to run a sync again.
- **Desktop settings**: only shown in the desktop app. Choose the default editor per file type and
  which files are opened when a collection is opened, see
  [Open in desktop editor](../getting-started/configuration/desktop-open.md).

API: `GET` and `POST /api/env`. See the [API documentation](../developer-guide/api/readme.md).

## Language

The interface is available in **English**, **Dutch** and **German**. The language follows the language
of your browser (`navigator.language`); there is no switch in the application. When the browser
language is not supported, English is used.

## Dark mode

Starsky follows the light or dark setting of your operating system or browser
(`prefers-color-scheme`). There is no switch in the application: change the appearance of your
operating system and the interface follows.

## Display options

The **Display options** menu in the archive and search views is described in
[Files and folders](files-and-folders.md#display-options). These switches are stored in the browser
(`localStorage`) or in the address of the page, they are not shared between devices.
