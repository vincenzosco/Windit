import sys
import unittest
from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parents[1]))

from tools.extract_assets import normalize_hex


class NormalizeHexTests(unittest.TestCase):
    def test_expands_android_rgb_as_opaque_argb(self):
        self.assertEqual(normalize_hex("#abc"), "#ffaabbcc")

    def test_expands_android_argb_nibbles(self):
        self.assertEqual(normalize_hex("#8abc"), "#88aabbcc")

    def test_prefixes_opaque_alpha_for_android_rgb24(self):
        self.assertEqual(normalize_hex("#112233"), "#ff112233")

    def test_preserves_android_argb32_and_normalizes_case(self):
        self.assertEqual(normalize_hex(" #8011AA33 "), "#8011aa33")


if __name__ == "__main__":
    unittest.main()
