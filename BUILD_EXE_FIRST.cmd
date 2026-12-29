@echo off
cd /d "%~dp0"
echo Building File Sorter FAC v2.8.0, running QA, and creating a ZIP...
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0package-windows.ps1"
if errorlevel 1 (
  echo.
  echo Build or QA failed. See error message above. No new release package produced.
  pause
  exit /b 1
)
echo.
echo Done. Open the dist folder to run FileSorter.exe
explorer.exe "%~dp0dist"
pause
