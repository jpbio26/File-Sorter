# File Sorter FAC — Foundation Update (v2.3.1)

The uploaded application identifies itself as **2.3.0**. This patch uses **2.3.1** rather than `1.0.1`, so update comparisons never confuse the new build with an older release.

## Changes

- **Branding:** application title and .NET assembly metadata use File Sorter FAC (File Automation & Cleanup).
- **Updates tab:** configure a public GitHub repository (`owner/repo`); save it, check for updates, view release notes, download progress, and choose to install.
- **Startup check:** if a repository is saved, check GitHub's most recent stable Release without blocking the main window.
- **Safe updater:** requires two official GitHub Release assets: `FileSorter.exe` and `FileSorter.exe.sha256` (just the 64-character lowercase SHA-256 value). HTTPS, file-size limits and SHA-256 checks prevent accidentally installing damaged or mismatched downloads. A temporary helper waits for the current program to exit, stages the new binary, backs up the old binary as `FileSorter.exe.previous`, then launches the updated app.
- **Duplicate comparison:** separate delete checkboxes for left and right preview panels, synchronized with the results table. The app refuses to select all files in an exact-SHA-256 duplicate group for deletion. Two confirmations and Recycle Bin-only handling remain.
- **Source tests:** expanded regression checks for version parsing, repository validation, and duplicate-group retention.

## Build on Windows

1. Extract this ZIP to a folder.
2. Open PowerShell in the extracted `FileSorter-Windows` folder.
3. Run `powershell -ExecutionPolicy Bypass -File .\build.ps1`.
4. Run `./FileSorter.exe --self-test self-test.txt` and `./FileSorter.exe --feature-test feature-test.txt` from PowerShell; check the exit status and inspect the reports.
5. Launch the freshly built `FileSorter.exe` and check the **Updates** tab and the **Duplicates** tab.

**A rebuilt Windows EXE is not included.** The executable in the uploaded archive was still version 2.3.0, so including it unchanged would misrepresent the update. The C# compiler used by this project is supplied with .NET Framework on Windows; a compatible Windows development environment is required.

## Setup GitHub Releases

1. Push the modified source and `.github/workflows/release.yml` to the **public** GitHub repository.
2. Make sure GitHub Actions is enabled and the workflow is allowed to create Releases.
3. Once the build and manual checks succeed, tag the release `v2.3.1` and push the tag. The provided workflow compiles and uploads `FileSorter.exe` and `FileSorter.exe.sha256` to the matching GitHub Release.
4. In the freshly built app, open **Updates** and enter your `owner/repo`, then click **Save repository**.
5. Click **Check for Updates**. Since the installed app is already v2.3.1, it should not offer the same version. When `v2.3.2` is published, it should detect the upgrade.
6. Users of the **older 2.3.0 EXE** must replace their app manually once to gain the new updater.

## Security and limitations

- SHA-256 values from the same GitHub Release prove download consistency, **not publisher identity**. For broad distribution, add signed releases and publisher verification before claiming cryptographic authenticity.
- Only public GitHub repositories are supported (no stored GitHub access tokens). Untrusted repositories must not be configured.
- The app should be placed in a folder writable by its user. When installed under protected directories, replacement can fail without an installer/elevation strategy; the previous version remains untouched.
- Automatic installation is attempted only after an explicit **Update Now** confirmation. **Later** means closing the release notification; updates are not installed without consent.
- Ordinary Git pushes do not count as releases. A version tag and published release assets are required.
- Update-specific errors are written to `FAC-update-error.txt` next to the EXE where permissions allow. Backups remain under `FileSorter.exe.previous`.
- Windows GUI execution and the EXE build still require testing on Windows.
