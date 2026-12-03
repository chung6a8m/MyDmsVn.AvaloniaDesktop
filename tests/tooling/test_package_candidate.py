"""Regression checks for AD-07A candidate verification."""

from pathlib import Path
import runpy
import tempfile
import unittest


PACKAGE = runpy.run_path(str(Path(__file__).resolve().parents[2] / "build/packaging/verify_candidate.py"))


class CandidateTests(unittest.TestCase):
    def test_extraction_preserves_files_and_refuses_to_install_over_existing_version(self):
        with tempfile.TemporaryDirectory() as work:
            work = Path(work)
            source = work / "publish"
            source.mkdir()
            (source / "asset").write_bytes(b"package file")
            hashes = PACKAGE["tree_hashes"](source)
            archive = work / "archive.tar.gz"
            PACKAGE["archive_package"](source, archive, hashes)
            install = work / "install"
            PACKAGE["install_package"](archive, install, hashes)
            self.assertEqual(hashes, PACKAGE["tree_hashes"](install))
            (install / "asset").write_bytes(b"local version")
            with self.assertRaises(FileExistsError):
                PACKAGE["install_package"](archive, install, hashes)
            self.assertEqual(b"local version", (install / "asset").read_bytes())

    def test_hash_mismatch_cannot_activate_an_install(self):
        with tempfile.TemporaryDirectory() as work:
            work = Path(work)
            source = work / "publish"
            source.mkdir()
            (source / "asset").write_bytes(b"package file")
            archive = work / "archive.tar.gz"
            PACKAGE["archive_package"](source, archive, PACKAGE["tree_hashes"](source))
            install = work / "install"
            with self.assertRaises(ValueError):
                PACKAGE["install_package"](archive, install, {"asset": "0" * 64})
            self.assertFalse(install.exists())
