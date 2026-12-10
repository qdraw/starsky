---
name: version-bump
description: Bump the Starsky release version across all projects (csproj, package.json, Info.plist, openapi.json) and stamp the matching history.md release header with today's date. Use when asked to bump, update or release a new version.
---

# Version bump

Run from the repo root. Never commit; leave that to the user.

1. **Pick the new version** (semver, e.g. `0.9.11`). If not given, increment the patch of the
   current `newVersion` in `starsky-tools/build-tools/app-version-update.js`.
2. **Update the default** in `starsky-tools/build-tools/app-version-update.js`:
   `let newVersion = "X.Y.Z";`
3. **Update `history.md`** (repo root, not `documentation/docs/advanced-options/history.md`, which
   is auto-copied by `documentation/scripts/prestart.js`):
   - If an `## version X.Y.Z - _(Unreleased)_ - 2026-?-? {#X.Y.Z}` block exists, change the
     header to `## version X.Y.Z - YYYY-MM-DD {#X.Y.Z}` using today's date.
   - Otherwise add a new block above the previous newest version (under `## List of versions`)
     with that header format.
4. **Run the script** (updates all projects):

   ```bash
   node starsky-tools/build-tools/app-version-update.js
   ```

   `✖ ... Version tag is not included` lines for test projects, `starsky/package.json` etc. are
   expected. Any other `✖` (e.g. unsupported version) needs fixing.
5. **Verify** with `git status --short` / `git diff --stat`: csproj, package.json, `Info.plist`
   (CFBundleVersion is computed) and `documentation/static/openapi/openapi.json` should change.
6. Report the version, date and changed-file count.
