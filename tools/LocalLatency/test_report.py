import tempfile
import unittest
from pathlib import Path
from report import summarize


class MeasurementTests(unittest.TestCase):
    def setUp(self):
        tmp = tempfile.TemporaryDirectory()
        self.addCleanup(tmp.cleanup)
        self.folder = Path(tmp.name)
        (self.folder/'events.csv').write_text('100,mouse,True\n200,mouse,False\n')
        (self.folder/'samples.csv').write_text(
            '80,255,False,False\n180,0,True,False\n280,2,False,False\n300,2,False,False\n')
        self.trace = self.folder/'trace.csv'
        self.trace.write_text(
            'ns,stage,frame,bits,audio\n'
            '10,missing,32,0,0\n105,mouse,0,0,0\n110,apply,0,0,0\n115,publish,5,0,0\n'
            '120,field,5,2048,3\n130,present,5,0,0\n190,missing,24,0,0\n'
            '205,mouse,0,0,0\n210,apply,0,0,0\n220,field,7,8,2\n'
            '225,publish,7,0,0\n230,present,7,0,0\n')

    def test_wrap_and_early_publication(self):
        result = summarize(self.folder)
        self.assertEqual(result['missing_fields'],1)
        self.assertEqual(result['missing_samples'],24)
        self.assertEqual(result['startup_missing_samples'],32)
        self.assertEqual(result['mouse']['count'],1)

    def test_unrelated_present_rejected(self):
        self.trace.write_text(self.trace.read_text().replace('present,5','present,6'))
        with self.assertRaisesRegex(ValueError,'presentation'):
            summarize(self.folder)

    def test_missing_release_rejected(self):
        samples = self.folder/'samples.csv'
        samples.write_text(samples.read_text().replace('2,False','2,True'))
        with self.assertRaisesRegex(ValueError,'Unmatched input'):
            summarize(self.folder)


if __name__ == '__main__':
    unittest.main()
