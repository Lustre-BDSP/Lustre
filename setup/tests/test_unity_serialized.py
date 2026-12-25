"""Legacy header dispatch must happen before interpreting Unity 7's larger serialized header."""
import importlib.util
from pathlib import Path
import struct
import unittest

spec = importlib.util.spec_from_file_location("unity_serialized_header_tests", Path(__file__).resolve().parents[1] / "lib/unity_serialized.py")
reader = importlib.util.module_from_spec(spec)
spec.loader.exec_module(reader)


class HeaderDispatchTests(unittest.TestCase):
    def test_classic_twenty_byte_header_routes_to_legacy_reader(self):
        # Authored header, no asset payload: the format dispatcher must not require the modern extended header.
        classic_header = struct.pack(">IIII", 0, 20, 19, 20) + bytes(4)
        with self.assertRaisesRegex(ValueError, "older files"):
            reader.Template(classic_header)

    def test_older_extended_header_routes_before_modern_metadata_validation(self):
        for version in (22, 28):
            with self.subTest(version=version):
                header = struct.pack(">IIII", 0, 48, version, 48) + bytes(32)
                with self.assertRaisesRegex(ValueError, "older files"):
                    reader.Template(header)


if __name__ == "__main__":
    unittest.main()
