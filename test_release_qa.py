"""Portable source-contract tests; do not replace native Windows tests."""
from pathlib import Path
import re
import unittest
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parent


def read(name):
    return (ROOT / name).read_text(encoding="utf-8")


def balanced_csharp(source):
    """Lexer-lite delimiter check that ignores C# literals/comments, not a compiler."""
    positions = []
    pairs = {')': '(', ']': '[', '}': '{'}
    i = 0
    mode = 'code'
    while i < len(source):
        c = source[i]
        nxt = source[i+1] if i+1 < len(source) else ''
        if mode == 'code':
            if c == '/' and nxt == '/': mode='line'; i+=2; continue
            if c == '/' and nxt == '*': mode='block'; i+=2; continue
            if c == '@' and nxt == '"': mode='verbatim'; i+=2; continue
            if c == '"': mode='string'; i+=1; continue
            if c == "'": mode='char'; i+=1; continue
            if c in '([{': positions.append((c, i))
            if c in ')]}':
                if not positions or positions[-1][0] != pairs[c]: return False
                positions.pop()
        elif mode == 'line':
            if c == '\n': mode = 'code'
        elif mode == 'block':
            if c == '*' and nxt == '/': mode='code'; i+=2; continue
        elif mode == 'verbatim':
            if c == '"':
                if nxt == '"': i+=2; continue
                mode='code'
        elif mode in ('string','char'):
            if c == '\\': i+=2; continue
            if c == ('"' if mode == 'string' else "'"): mode='code'
        i+=1
    return not positions and mode in ('code','line')


class UnifiedReleaseQA(unittest.TestCase):
    def test_all_csharp_bracket_balances(self):
        for path in ROOT.glob('*.cs'):
            with self.subTest(file=path.name):
                self.assertTrue(balanced_csharp(read(path.name)), path.name)

    def test_all_csharp_sources_in_build(self):
        build=read('build.ps1')
        listed = set(re.findall(r"'([A-Za-z0-9_]+\.cs)'",build))
        self.assertEqual(listed, {path.name for path in ROOT.glob('*.cs')}, 'All C# files must be explicitly listed for compilation')

    def test_version_consistent(self):
        cs=read('FileSorter.cs')
        for required in ['AssemblyVersion("2.8.0.0")','AssemblyFileVersion("2.8.0.0")','Version = "2.8.0"']:
            self.assertIn(required,cs)
        root=ET.fromstring(read('app.manifest'))
        ns={'a':'urn:schemas-microsoft-com:asm.v1'}
        identity=root.find('a:assemblyIdentity',ns)
        self.assertIsNotNone(identity)
        self.assertEqual(identity.attrib['version'],'2.8.0.0')

    def test_ci_release_gated_by_windows_qa(self):
        workflow=read('.github/workflows/release.yml')
        self.assertLess(workflow.index('Run Windows engine and feature regression tests'),workflow.index('Publish verified release assets'))
        self.assertIn('qa-windows.ps1 -SkipBuild',workflow)
        self.assertIn('FileSorter.exe.sha256',workflow)
        script=read('qa-windows.ps1')
        for term in ['2.8.0.0','--self-test','--feature-test','StartsWith(\'PASS:\')','-Wait -PassThru']:
            self.assertIn(term,script)

    def test_sort_preview_and_persistent_undo(self):
        ui=read('SorterWindow.cs'); history=read('OperationHistory.cs')
        for term in ['new DataGridViewCheckBoxColumn {Name="include"','r.Included','SortHistory.Stage(p)','SortHistory.Complete(entry)','SortHistory.Restore(id)','History & Undo']:
            self.assertIn(term,ui)
        for term in ['sort-history.jsonl','FileShare.Read','FileMode.Append','File.Exists(entry.Source)','FileSafety.Verify(reverse)','Source = entry.Target']:
            self.assertIn(term,history)

    def test_cleanup_requires_explicit_confirmation(self):
        ui=read('CleanupUI.cs'); scan=read('CleanupTools.cs')
        for term in ['selectedEmptyFolders','selectedLargeFiles','grid.VirtualMode = true','grid.CellValueNeeded','grid.CellValuePushed','ConfirmCleanup','Confirmation 1 of 2','Confirmation 2 of 2','RecycleService.SendEmptyFolder','RecycleService.Send(file']:
            self.assertIn(term,ui)
        for term in ['RequireSafeRoot','ValidateEmptyFolder','Path.GetPathRoot','Directory.EnumerateFileSystemEntries','FileAttributes.ReparsePoint','token.ThrowIfCancellationRequested']:
            self.assertIn(term,scan)
        self.assertNotIn('File.Delete(',scan)
        self.assertNotIn('Directory.Delete(',scan)

    def test_duplicate_copy_retention(self):
        s=read('Updater.cs'); ui=read('SorterWindow.cs')
        for term in ['DuplicateSelection.CanSelect','DuplicateSelection.LeavesCopy','ChangeComparisonCheck','RefreshComparisonChecks','ConfirmRecycleDialog']:
            self.assertIn(term,ui)
        self.assertIn('g.Count() > 1 && g.All(x => selected.Contains(x.Path))',s)

    def test_updater_checks_release_and_checksum(self):
        s=read('Updater.cs')
        for term in ['releases/latest','ReleaseClient', 'SHA256.Create()','File.Replace(staged, target, backup, true)','IsNewer','DownloadVerified','ReadExpectedChecksum','FileSorter.exe.sha256']:
            self.assertIn(term,s)


    def test_polish_virtual_tables_and_theme_persistence(self):
        cleanup=read('CleanupUI.cs'); ui=read('SorterWindow.cs')
        self.assertIn('emptyGrid.RowCount = found.EmptyFolders.Count;', cleanup)
        self.assertIn('largeGrid.RowCount = found.LargeFiles.Count;', cleanup)
        self.assertNotIn('emptyGrid.Rows.Add(', cleanup)
        self.assertNotIn('largeGrid.Rows.Add(', cleanup)
        self.assertIn('grid.CellValuePushed', cleanup)
        self.assertIn('DisplayCleanupResults', cleanup)
        self.assertIn('cleanupWarnings.Enabled', cleanup)
        self.assertIn('selectedEmptyFolders.Contains(path)', cleanup)
        self.assertIn('selectedLargeFiles.Contains(file.Path)', cleanup)
        self.assertIn('historyGrid.VirtualMode=true',ui)
        self.assertIn('historyGrid.RowCount = entries.Count',ui)
        self.assertNotIn('historyGrid.Rows.Add(',ui)
        self.assertIn('Environment.SpecialFolder.LocalApplicationData',ui)
        self.assertIn('legacyThemePreference',ui)

    def test_stability_streaming_scan_and_accessible_responsive_ui(self):
        scan=read('CleanupTools.cs'); ui=read('CleanupUI.cs'); main=read('SorterWindow.cs')
        self.assertIn('dir.EnumerateFileSystemInfos()', scan)
        self.assertNotIn('dir.GetFiles()',scan)
        self.assertNotIn('dir.GetDirectories()',scan)
        self.assertIn('fullyEnumerated && !anyEntry',scan)
        self.assertIn('result.TotalWarnings',scan) if 'result.TotalWarnings' in scan else self.assertIn('TotalWarnings',scan)
        self.assertIn('Warnings.Count < 200',scan)
        self.assertIn('Action<int,int> progress', scan)
        self.assertIn('FlowHeight(actions, available)',ui)
        self.assertIn('outer.SizeChanged',ui)
        self.assertIn('AccessibleName', ui)
        self.assertIn('cleanupToken.Token',ui)
        self.assertIn('KeyPreview = true',main)
        self.assertIn('source.SelectAll()',main)
        self.assertIn('tabs.SelectedIndex=tab',main)

    def test_foundation_and_full_release_docs(self):
        readme=read('README.md')
        for term in ['2.8.0','History & Undo','Cleanup Tools','qa-windows.ps1']:
            self.assertIn(term,readme)
        for filename in ['QA_REPORT.md','RELEASE_INSTRUCTIONS.md','CHANGELOG.md']:
            self.assertTrue((ROOT/filename).is_file(),filename)

    def test_windows_exe_creation_and_distribution_workflow(self):
        builder=read('build.ps1')
        self.assertIn('csc.exe',builder)
        self.assertIn('FileSorter.exe',builder)
        self.assertIn('Assembly',read('FileSorter.cs'))
        packaging=read('package-windows.ps1')
        for term in ['FileSorter.exe.sha256','Compress-Archive','dist','Get-FileHash']:
            self.assertIn(term,packaging)
        workflow=read('.github/workflows/windows-exe.yml')
        for term in ['windows-latest','Run native Windows regression tests','actions/upload-artifact@v4','File-Sorter-FAC-v2.8.0-Windows']:
            self.assertIn(term,workflow)
        self.assertIn('package-windows.ps1', read('.github/workflows/release.yml'))
        self.assertIn('BUILD_EXE_FIRST.cmd',read('README.md'))

    def test_unified_executable_tabs(self):
        source=read('SorterWindow.cs')
        for tab in ['tabs.TabPages.Add(sortPage)','tabs.TabPages.Add(historyPage)','tabs.TabPages.Add(cleanupPage)','tabs.TabPages.Add(duplicatePage)','tabs.TabPages.Add(updatesPage)']:
            self.assertIn(tab,source)
        self.assertIn('Text = AppInfo.Name + " v" + AppInfo.Version',source)

if __name__ == '__main__':
    unittest.main()
