# QA report: File Sorter FAC v2.8.0

Tested on Windows 11 on 2026-12-30 with the compiled EXE. This was the first native build of the v2.4 to v2.8 changes.

## Fixed in this build

- The source did not compile (four `Padding` errors).
- **Undo never worked.** History saved file times in milliseconds but compared them exactly, so every restore was refused.
- One damaged history line made the whole history unreadable.
- Cleanup, History and Updates were cut off or overlapping in small windows.
- The feature tests could not pass on any PC: they ran cleanup in a protected folder and compared against an old version number.
- `package-windows.ps1 -SkipBuild` reported a failure after the tests passed.

## Automated tests

- Engine self-test: passed.
- Feature test: passed. It covers the five tabs at window sizes from 620x480 to 1920x1040 and at simulated 100%, 125% and 150% scaling.
- Python tests: passed.

## Checked separately with disposable files

- Undo: 20 of 20 files restored with their original dates.
- Recycle Bin: a file and an empty folder were sent.
- Update installer, run locally: a wrong checksum was rejected; a correct one replaced the EXE, kept a backup and restarted the app.

## Not tested

- Downloading an update from a real GitHub release.
- Real 100% and 150% Windows display settings, and other PCs or Windows 10.
- Clicking through every dialog by hand.
