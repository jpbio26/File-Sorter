# Release checklist

1. Update the version in `FileSorter.cs`, `app.manifest`, `build.ps1`, `qa-windows.ps1`, `package-windows.ps1`, both workflow files and the tests.
2. Add the changes to `CHANGELOG.md`.
3. Run `powershell -ExecutionPolicy Bypass -File .\package-windows.ps1`. It stops if the build or a test fails.
4. Open `dist\FileSorter.exe` and try it on a folder of test files: sort, undo, scan for duplicates and clean up.
5. Commit and push to `main`, then wait for the **Build FAC Windows EXE** workflow to pass.
6. Push a tag that matches the version, for example `v2.8.0`. The release workflow publishes `FileSorter.exe`, `FileSorter.exe.sha256` and the ZIP.

A normal push does not update installed copies. The **Updates** tab only sees published releases, and the repository must be public.

The checksum detects a damaged download. It does not prove who made the file; that needs a code-signing certificate.
