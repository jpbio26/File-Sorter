from pathlib import Path
import re, unittest
R=Path(__file__).parent
class Integration(unittest.TestCase):
 def test_version(self):
  version="2.8.0"
  self.assertIn('public const string Version = "'+version+'"',(R/'FileSorter.cs').read_text())
  self.assertIn(version+'.0',(R/'app.manifest').read_text())
 def test_build_inputs(self):
  s=(R/'build.ps1').read_text()
  names = re.findall(r"'([A-Za-z0-9_]+\.cs)'",s)
  self.assertEqual(set(names),{p.name for p in R.glob('*.cs')})
 def test_history_and_preview(self):
  s=(R/'SorterWindow.cs').read_text()
  for flag in ['SortHistory.Stage','SortHistory.Complete','SortHistory.Restore','new DataGridViewCheckBoxColumn {Name="include"']:
   self.assertIn(flag,s)
  self.assertIn('sort-history.jsonl',(R/'OperationHistory.cs').read_text())
 def test_updater_preserved(self):
  s=(R/'Updater.cs').read_text()
  self.assertIn('GetLatest',s)
  self.assertTrue((R/'.github/workflows/release.yml').exists())
 def test_cleanup_integrated(self):
  for name in ['CleanupUI.cs','CleanupTools.cs'] : self.assertTrue((R/name).exists())
  self.assertIn('RecycleService.SendEmptyFolder',(R/'CleanupUI.cs').read_text())
  self.assertIn('ValidateEmptyFolder',(R/'CleanupTools.cs').read_text())
  self.assertIn('DuplicateEngine.VerifyForDeletion',(R/'CleanupUI.cs').read_text())

if __name__=="__main__":unittest.main()
