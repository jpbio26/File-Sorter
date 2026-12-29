# File Sorter FAC

**File Automation & Cleanup.** A Windows desktop app that sorts messy folders, renames files in batches, finds duplicates and cleans up empty folders and large files. You see a preview before anything changes, and deleted items only go to the Recycle Bin.

Version 2.8.0 | Windows 10/11 | No installer needed | Created by **John Paul Bio**

## Features

| Tab | What it does |
| --- | --- |
| **Sort & Rename** | Sorts files by type, by date, or by type then date. Preview every destination, untick files you want to leave alone, and rename in batches. |
| **History & Undo** | Keeps a list of every sorted file and moves it back to its original folder when you ask. |
| **Cleanup Tools** | Finds empty folders and large files. You choose what to recycle. |
| **Duplicates** | Finds identical files, similar names and similar images, with previews side by side. |
| **Updates** | Checks a public GitHub repository for a newer release, verifies the download and installs it. |

It also has light and dark themes, and keyboard shortcuts: `Ctrl+1` to `Ctrl+5` switch tabs, `Ctrl+L` jumps to the source folder.

## Run the app

Double-click `FileSorter.exe`. It needs .NET Framework 4.5 or newer, which is already part of Windows 10 and 11.

The EXE is not code-signed, so Windows SmartScreen may show a warning the first time.

## How to use it

### Sort and rename

1. Choose the **Source folder**. Leave **Save into** blank to sort inside the same folder.
2. Choose how to sort, then click **Load / Preview**. Nothing has moved yet.
3. Untick files you want to skip. Double-click a **New name** cell (or press `F2`) to rename a file.
4. Click **Rename & Sort** to move the files, or **Rename only** to keep them where they are.

**Batch rename** accepts `{number}`, `{name}` and `{date}`. For example, `Vacation_{number}` gives `Vacation_001.jpg`.

Only files directly inside the source folder are sorted. Subfolders are left alone.

### Undo a sort

Open **History & Undo**, select a row marked **Moved**, and click **Restore selected**. A file is not restored if it changed after the move or if its original location is already in use. Undo covers sorting, not **Rename only**.

### Clean up

Open **Cleanup Tools** and click **Scan cleanup**. The large-file limit starts at 500 MB and can be changed. Tick the items you want to recycle, then confirm twice. A folder that only contains empty folders appears after you clear those and scan again.

### Find duplicates

Choose what to look for and click **Scan duplicates**. **Exact duplicate** means the files are identical (SHA-256). **Similar name** and **Similar image** are only possible matches, so check the previews first. The app never lets you delete every copy of an identical file.

## Safety

- Existing files are never overwritten. A name conflict gets a number, such as `photo (1).jpg`.
- Files that changed after the preview or scan are not touched.
- Deleting always needs two confirmations and only uses the Recycle Bin, on local drives.
- Hidden files, system files and linked folders are skipped.
- Cleanup refuses whole drives, Windows, Program Files and AppData.

Sorting keeps file contents and dates. It does not copy Windows permissions or alternate data streams.

## Build from source

Double-click `BUILD_EXE_FIRST.cmd`. It builds the app with the C# compiler included in Windows, runs the tests, and puts the EXE and a ZIP in `dist`.

You can also run the steps yourself:

```powershell
powershell -ExecutionPolicy Bypass -File .\build.ps1
powershell -ExecutionPolicy Bypass -File .\qa-windows.ps1
powershell -ExecutionPolicy Bypass -File .\package-windows.ps1
python -m unittest
```

`build.ps1` only builds, `qa-windows.ps1` builds and tests, and `package-windows.ps1` does both and creates the ZIP. See [QA_REPORT.md](QA_REPORT.md) for what has been tested.

GitHub Actions builds and tests every push to `main`. Pushing a tag such as `v2.8.0` publishes a release that the **Updates** tab can install. See [RELEASE_INSTRUCTIONS.md](RELEASE_INSTRUCTIONS.md).

## Command-line version

`file_sorter.py` is a small sorter for Python 3.10 or newer. It needs no extra packages, and it has no undo.

```powershell
python file_sorter.py "D:\Messy folder" --by type
python file_sorter.py "D:\Messy folder" --by type --apply
```

The first command only shows a preview. Add `--apply` to move the files. Other options: `--by date`, `--by type-date`, `--granularity day|month|year`, `--date-field created|modified` and `--output "D:\Organized"`.

## Where settings are saved

The theme, sorting history and update repository are stored in `%LOCALAPPDATA%\FileSorterFAC`.

## Credits

Created by **John Paul Bio**. Copyright (c) 2026 John Paul Bio.
