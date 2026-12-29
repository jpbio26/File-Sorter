# Changelog

## 2.8.0 — All-in-One (source + automatic Windows EXE build)
- Consolidates Foundation Update, Smart Sorting, Cleanup Tools, and Stability & Optimization in one version.
- Adds one-click Windows BUILD_EXE_FIRST.cmd, package-windows.ps1, and dist/ output.
- Adds GitHub Actions build on push/manual runs, downloadable EXE artifact, and tagged releases.
- Keeps prior features, operation history, updater and Recycle Bin safeguards.
- Fixed four compile errors, so the app now builds.
- Fixed Undo: restores were always refused because saved file times lost precision.
- A damaged history line no longer hides the rest of the history.
- Cleanup, History and Updates now scroll on small windows instead of being cut off.
- Fixed feature tests that could not pass, and extended the layout checks to all five tabs.
- Fixed `package-windows.ps1 -SkipBuild` reporting a failure after the tests passed.
- Rewrote the README and QA report, and added author credits.

## 2.7.0 — Stability & Optimization (source release candidate)
- Streaming cleanup scanner; cancel and periodic progress status.
- Bounded cleanup warning storage with total warning count.
- Adaptive cleanup toolbar height for compact and high-DPI windows.
- Keyboard navigation and accessible names/descriptions for primary controls.
- Added scan and diagnostics regression checks, preserving existing features.
- Pending: Windows build and manual GUI/install QA.


## 2.6.1 — UI Polish & Performance (source release candidate)
- Virtualized cleanup scan grids for large folders and large-file result sets; selections now use path sets instead of row tags.
- Virtualized the persistent History & Undo grid; preserved original journal format and restore safeguards.
- Added cleanup result empty-state messages, warning details, selected-file counts and compact toolbar wrapping.
- Moved theme preference storage to LocalAppData with automatic fallback for older settings.
- Extended portable source checks and Windows GUI regression tests for 2,000 virtual cleanup entries.
- Retains v2.6.0 updater, improved duplicate finder, sorting preview, undo and safe cleanup.
- Native Windows build, update installation and Recycle Bin verification remain outstanding.

## 2.6.0 — Unified Smart Sorting & Cleanup (source release candidate)

- Consolidates all features introduced in 2.3.1, 2.4.0 and 2.5.0 into a single source package.
- Smart Preview with per-file selection; persistent History & Undo for completed sorting moves.
- Empty Folder Cleaner, Large File Finder and two-step Recycle Bin confirmations.
- GitHub Releases updater, improved duplicate selection and FAC branding.
- Adds regression cases for undo conflicts, changed files, cleanup path boundaries and cancellation.
- Makes the GitHub release workflow run Windows engine and feature tests before publishing assets.
- Adds qa-windows.ps1 for reproducible Windows build/version/engine/feature checks.

## 2.5.0 — Cleanup Tools
- Empty Folder Cleaner and Large File Finder with protected cleanup and Recycle Bin-only actions.

## 2.4.0 — Smart Sorting
- Per-file sorting preview, persistent sorting history and manual Undo & Restore.

## 2.3.1 — Foundation Update
- GitHub updater, duplicate comparison checkboxes, application branding and version metadata.

## 2.3.0 — Original Windows GUI baseline
- Sorting, renaming, duplicate detection, Recycle Bin deletion, image previews and themes.
