---
description: "Deleted files in Starsky go to the system trash or recycle bin first, so you can restore them."
title: "Trash: Delete and Restore Photos Safely"
sidebar_label: "Trash"
---

# Trash

When you delete a file in Starsky, it is not permanently removed. Instead, the app moves the file to the system trash (on macOS and Linux) or the recycle bin (on Windows). This approach ensures that files can be easily restored using the built-in recovery features of your operating system, providing an extra layer of safety for accidental deletions.

On Linux the FreeDesktop.org trash (`~/.local/share/Trash`, or `$XDG_DATA_HOME/Trash`) is used, so the files show up in the trash of GNOME, KDE, XFCE, Cinnamon, MATE and other desktops and can be restored from there. On other platforms (e.g. FreeBSD), or when `useSystemTrash` is disabled, Starsky uses its own internal trash. In this case, deleted files are tagged with `!delete!` and are only recoverable from within the app, not through your operating system.

![Rename](../assets/trash_detailview_v056.gif)

_Screenshot from: internal database_

## Settings

- `useSystemTrash` (`app__UseSystemTrash`): force the system trash on (`true`) or off (`false`). The shipped
  `appsettings.json` sets it to `true`; without that key (for example a custom config) the internal trash is used.
  The system trash is only used on macOS, Windows and Linux, and not when running as root or in a non-interactive session. On Linux a desktop session (`DISPLAY` or `WAYLAND_DISPLAY`) is also required, so headless servers keep using the internal trash.

## How it works

1. **Move to trash**: the app moves the selected file(s) to the system trash, or, with the internal trash, adds
   the `!delete!` tag to the file. With the internal trash the file stays on disk and in the database.
2. **Trash view**: files with the `!delete!` tag are listed in the trash view (`/api/search/trash`).
3. **Permanent delete**: from the trash view you can remove the files from the disk. The server only
   removes files that contain the `!delete!` tag, other files are rejected.

Removing the `!delete!` tag from a file in the internal trash brings it back in the normal views.
When collections are used, files with the same name before the extension (for example a `.jpg` and a raw)
are moved or deleted together.

## API

| Endpoint | Method | Description |
|---|---|---|
| `/api/trash/move-to-trash` | POST | Move files to the trash (`f`: sub paths separated by `;`, `collections`) |
| `/api/trash/detect-to-use-system-trash` | GET | Returns if the system trash is used |
| `/api/search/trash` | GET | List the files in the internal trash |
| `/api/delete` | DELETE | Permanently remove files that have the `!delete!` tag (`f`, `collections`) |

See the [API reference](../developer-guide/api/readme.md) for all endpoints.

## Related features

- [Files and folders](files-and-folders.md): manage your folders
- [Synchronization](synchronization.md): sync after restoring files
- [Stacks](stacks.md): deleting stacked files
