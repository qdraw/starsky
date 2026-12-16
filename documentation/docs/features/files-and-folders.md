---
description: "Starsky works directly on the folders on disk: create, move, rename and delete files and folders in the web interface."
title: "Manage Photo Files and Folders in Starsky"
sidebar_label: "Files and folders"
---

# Files and folders

Starsky works on the folders on disk, so changes you make in the web interface are changes on disk.

## Create a folder

Open the menu in the archive and choose **Create folder**, enter a name and confirm.
The folder is created inside the current folder on disk.

API: `POST /api/disk/mkdir`

## Move or rename files and folders

Use the move option to change the location or the name of a file or folder. Starsky updates the database
and, for a file with related files (collections, for example a RAW and its sidecar), moves them together.
Move a file or folder to the [trash](trash.md) to remove it.

API: `POST /api/disk/rename`

## Synchronize manually

When files were changed outside Starsky, use **More** > **Synchronize manually** to update the
database for the current folder. See [Synchronization](synchronization.md) for automatic options.

API: `POST /api/synchronize`

## Display options

The **Display options** menu has switches for:

- **Hide Raw files** (collections): show a RAW and JPEG pair as one item
- **Small loading**: load smaller images for a faster overview
- **Realtime updates**: update the view when something changes (see [Realtime](realtime.md))
- **Sort**: order the items by file name or by image format

See [Preferences and appearance](preferences.md) for the language, dark mode and the app settings.

## Related features

- [Synchronization](synchronization.md): keep the database and disk in sync
- [Rename photos](rename-single.md): rename files and folders
- [Trash](trash.md): delete and restore
- [Stacks](stacks.md): group RAW and JPEG files
