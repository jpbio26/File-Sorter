from datetime import datetime
import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest
import file_sorter


class SorterTests(unittest.TestCase):
    def setUp(self):
        self.temp = tempfile.TemporaryDirectory()
        self.addCleanup(self.temp.cleanup)
        self.root = Path(self.temp.name)

    def cli(self, *args):
        result = subprocess.run([sys.executable, file_sorter.__file__, str(self.root), *args],
                                capture_output=True, text=True)
        self.assertEqual(result.returncode, 0, result.stderr)

    def test_preview(self):
        (self.root / 'a.pdf').write_bytes(b'pdf')
        self.cli()
        self.assertEqual([p.name for p in self.root.iterdir()], ['a.pdf'])

    def test_type_and_duplicates(self):
        dest = self.root / 'Sorted/Images'
        dest.mkdir(parents=True)
        (dest / 'a.JPG').write_bytes(b'old')
        (self.root / 'a.JPG').write_bytes(b'new')
        (self.root / 'b.pdf').write_bytes(b'pdf')
        (self.root / 'c.xyz').write_bytes(b'unknown')
        (self.root / 'Keep').mkdir()
        (self.root / 'Keep/stay.txt').write_bytes(b'stay')
        self.cli('--apply')
        self.assertEqual((dest / 'a.JPG').read_bytes(), b'old')
        self.assertEqual((dest / 'a (1).JPG').read_bytes(), b'new')
        self.assertFalse((self.root / 'a.JPG').exists())
        self.assertTrue((self.root / 'Sorted/Documents/b.pdf').exists())
        self.assertTrue((self.root / 'Sorted/Others/c.xyz').exists())
        self.assertTrue((self.root / 'Keep/stay.txt').exists())

    def test_creation_date(self):
        source = self.root / 'a.txt'
        source.write_bytes(b'data')
        info = source.stat()
        stamp = getattr(info, 'st_birthtime', None)
        if stamp is None and sys.platform != 'win32':
            self.skipTest('No creation date on filesystem')
        expected = datetime.fromtimestamp(stamp if stamp is not None else info.st_ctime).strftime('%Y-%m-%d')
        self.cli('--by', 'date', '--granularity', 'day', '--apply')
        self.assertEqual((self.root / 'Sorted' / expected / 'a.txt').read_bytes(), b'data')

    def test_modified_combined(self):
        source = self.root / 'a.pdf'
        source.write_bytes(b'pdf')
        stamp = datetime(2020, 2, 3, 12).timestamp()
        os.utime(source, (stamp, stamp))
        self.cli('--by', 'type-date', '--date-field', 'modified', '--granularity', 'day', '--apply')
        dest = self.root / 'Sorted/Documents/2020-02-03/a.pdf'
        self.assertEqual(dest.read_bytes(), b'pdf')
        self.assertAlmostEqual(dest.stat().st_mtime, stamp)

    def test_never_overwrites(self):
        source, target = self.root / 'a', self.root / 'b'
        source.write_bytes(b'new')
        target.write_bytes(b'old')
        with self.assertRaises(FileExistsError):
            file_sorter.move_file(source, target)
        self.assertEqual(source.read_bytes(), b'new')
        self.assertEqual(target.read_bytes(), b'old')


if __name__ == '__main__':
    unittest.main()
