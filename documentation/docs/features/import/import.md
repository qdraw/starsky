---
description: "Import photos from a camera, SD card or any folder into your Starsky library, with rename and duplicate detection."
title: "Import Photos from a Camera or SD Card"
sidebar_label: "Import"
---

# Import

With the import tool, you can now import from a camera or SD card (or anywhere on your computer) to
the application library.
We've also added a new feature - autofill datetime based on EXIF data. EXIF data is the data that is
stored in the image file.

Transferring the photos and videos from your camera to your photo library is not complicated, but
often a manual task.
Yet this is easy to automate. You connect your SD card or USB cable and the computer does the rest
of the process independently.
If your photo library has more structure, for example by organizing the photos by date, you can also
configure this in the settings.

## Types of import
- [Mount Watcher CLI to Auto Import](mountwatchercli.md)
- [Cloud Import](cloudimport.md)
- Manual import (this page)

## Run the importer

![Import](../../assets/import_v052.gif)

Import is by default done by the metadata field that contains the datetime the picture is made
If that field is not available, the file creation date is used.
When the metadata isn't available it will try to read the date from the filename.

## Conditional Import Configuration

The `Import` system in Starsky has been enhanced to support **conditional rules** for both:

- Setting the **folder structure** dynamically based on image metadata
- Assigning a **ColorClass** at import time based on conditions

This is a **breaking change** from the previous version, where the folder structure was a single
flat string. You must now use the new rule-based configuration format.

---

## 📂 Structure Rules

You can now define rules that dynamically determine the import path structure based on image
metadata, such as image format or origin. This is configured using the `Structure` object.

### 🔧 Configuration Example

```json
{
    "Structure": {
        "DefaultPattern": "/yyyy/MM/yyyy_MM_dd*/yyyyMMdd_HHmmss_{filenamebase}.ext",
        "Rules": [
            {
                "Conditions": {
                    "ImageFormats": ["png"]
                },
                "Pattern": "/yyyy/MM/yyyy_MM_dd*/\\screen\\sho\\t/yyyyMMdd_HHmmss_{filenamebase}.ext"
            },
            {
                "Conditions": {
                    "Origin": "test"
                },
                "Pattern": "/yyyy/MM/yyyy_MM_dd_\\t/yyyyMMdd_HHmmss_{filenamebase}.ext"
            }
        ]
    }
}
```

### 📘 Explanation

- `DefaultPattern`: The fallback pattern used when no rules match.
- `Rules`: An array of conditional structure overrides.
- `Conditions`: Metadata that must match to apply the `Pattern`.

#### Supported `Conditions`

- `"ImageFormats"`: List of formats (e.g. `"png"`, `"jpg"`)
- `"Origin"`: A string passed through by the importer or calling service

#### Pattern Placeholders

| Placeholder             | Description                            |
| ----------------------- | -------------------------------------- |
| `{filenamebase}`        | Original filename without extension    |
| `.ext`                  | File extension, including the dot      |
| `yyyy`, `MM`, `dd`, etc | Date parts based on file creation date |

---

## 🎨 ImportTransformation Rules

You can also define rules to assign a `ColorClass` to images automatically upon import, based on the
same metadata.

### 🔧 Configuration Example

```json
{
    "ImportTransformation": {
        "Rules": [
            {
                "Conditions": {
                    "Origin": "test"
                },
                "ColorClass": 2
            },
            {
                "Conditions": {
                    "ImageFormats": ["png"]
                },
                "ColorClass": 2
            }
        ]
    }
}
```

### 📘 Explanation

Each rule checks for matching `Conditions`. If matched, the specified `ColorClass` is applied to the
imported image.

---

## 💥 Breaking Change Notice

The previous import configuration used a flat string:

```json
"Structure": "/yyyy/MM/yyyy_MM_dd/yyyyMMdd_HHmmss_{filenamebase}.ext" // legacy
```

This has been **replaced** by the rule-based system above. Any existing configurations must be
updated to the new format.

---

## ✅ Benefits

- More intelligent imports based on image metadata
- Easier categorization (e.g. screenshots vs DSLR)
- Automate tagging with `ColorClass`
- Test imports can be tracked and stored separately

---

## 📎 Notes

- Rules are evaluated in order; the first matching rule wins.
- If no rules match, the `DefaultPattern` (or no `ColorClass`) is used.
- `Origin` is passed via the API or CLI when importing files.

---

## 🧪 CLI Example with Origin

```bash
starskyimportercli --path "/photos/test" --origin "test"
```

## 📷 CLI Example: Scan for Camera Storages

You can use the `--camera` option with `starskyimportercli` to automatically scan for camera storage devices, such as SD cards, connected to your computer. This is useful for quickly finding and importing from external camera media without manually specifying the path.

**Usage:**

```bash
starskyimportercli --camera --recursive
```

**How it works:**

- When `--camera` is specified, the tool scans for connected camera storage devices (like SD cards).
- The `--path` option must **not** be specified when using `--camera`.
- It is recommended to also use `--recursive` to ensure all subfolders on the camera storage are included in the import.

**Note:**

- This feature is especially useful for quickly importing all photos and videos from a camera card.
- If both `--camera` and `--path` are provided, the command will not work as expected.

**How camera storage is detected:**

The following checks are performed to identify camera storage devices:

1. Filter writable, ready volumes
2. File system heuristic — FAT or exFAT
3. DCIM folder (standard for cameras)
4. Camera-like directory structure (to search for alternatives)

These 4 checks help ensure that only valid camera storage devices are scanned and imported.

## Troubleshooting: Access to Path is denied on macOS
See [Troubleshooting: Access to Path is denied on macOS](troubleshooting-access-to-path-macos.md)

## Import Backup

Starsky can optionally create a fixed-structure backup copy of imported files. The backup filename uses a deterministic timestamp + original name format; for example:

20260326_082007_Schermafbeelding-2026-03-26-om-082007.png

Enable the feature via environment variables:

```json
"app__ImportBackup__Enabled": "true",
"app__ImportBackup__StorageFolder": "/data/backup_camera/1/"
```

Or set the same values in `appsettings.json` under the `ImportBackup` section:
Patching appsettings with `appsettings.patch.json` can also be used in this feature

```json
"ImportBackup": {
    "Enabled": "false",
    "StorageFolder": "/data/backup_camera/1/"
}
```

When enabled, imported files are copied to the configured storage folder using the fixed filename structure above. Use this to keep an immutable backup of original camera imports.

## Large files and zip archives

Files up to 100 MB are sent in one request to `POST /api/upload` or `POST /api/import`. Larger
files (up to 20 GB) are sent in chunks of at most 100 MB to `POST /api/upload/chunk` or
`POST /api/import/chunk`; the web interface does this automatically for files above 50 MB.

Headers for the chunk endpoints (the body is the raw chunk, `application/octet-stream`):

| Header        | Description                                                                          |
|---------------|--------------------------------------------------------------------------------------|
| `upload-id`   | Unique id (8-64 characters: letters, digits, `_` or `-`) shared by all chunks of a file |
| `chunk-index` | 0-based number of this chunk                                                         |
| `chunk-total` | Total number of chunks (max 1000)                                                    |
| `filename`    | Name of the file                                                                     |
| `file-sha256` | Hex SHA-256 of the whole file, required on the last chunk                            |
| `file-size`   | Optional size of the whole file in bytes, verified after merging                     |
| `to`          | Upload only: the folder to upload to                                                 |
| `overwrite`   | Upload only: `true` replaces an existing file with the same name                     |

A chunk that is stored returns `202`; the last chunk returns the normal upload/import result. A
merged file with the wrong size or checksum returns `422`. Unfinished uploads are removed after
24 hours and one user can have at most 10 at the same time.

By default an uploaded file that already exists in the folder is not replaced: the new file gets a
suffix (`_1`, `_2`). Send the header `overwrite: true` to `/api/upload` or `/api/upload/chunk` to
replace it.

Uploaded and imported `.zip` files are expanded and the supported files inside are processed.
Limits: 10,000 entries, 10 GB in total, 2 GB per file and a compression ratio of at most 100:1.
Archives that exceed these limits, or contain no supported files, return `415`.

## Mount watcher
See [Mount Watcher CLI to Auto Import](mountwatchercli.md)

## Related

- [Mount Watcher CLI to Auto Import](mountwatchercli.md)
- [Cloud Import](cloudimport.md)