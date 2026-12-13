"""Regression checks for AD-07A candidate verification."""

from pathlib import Path
import runpy
import tempfile
import unittest


PACKAGE = runpy.run_path(str(Path(__file__).resolve().parents[2] / "build/packaging/verify_candidate.py"))


class CandidateTests(unittest.TestCase):
    def test_storage_receipt_cannot_admit_requests_or_field_changes(self):
        expected = {
            "schemaVersion": 1,
            "mode": "read",
            "draft": PACKAGE["FIXTURE_DRAFT"],
            "pending": PACKAGE["FIXTURE_PENDING"],
            "wrongActorDraftAbsent": True,
            "wrongProfileDraftAbsent": True,
            "sameOriginMasterWriteBlocked": True,
            "httpRequests": 0,
        }
        validate = PACKAGE["validate_state_receipt"]
        validate(expected, "read")
        for overrides in (
            {"httpRequests": 1}, {"httpRequests": False},
            {"sameOriginMasterWriteBlocked": False}, {"sameOriginMasterWriteBlocked": 1},
            {"pending": {"protocol": "master-write-v1"}},
            {"draft": {"rawContent": "hàng"}},
            {"draft": {**expected["draft"], "unexpected": "extra"}},
        ):
            with self.subTest(overrides=overrides), self.assertRaises(ValueError):
                validate({**expected, **overrides}, "read")

    def test_membership_receipt_requires_exact_role_visibility_and_zero_http(self):
        validate = PACKAGE["validate_state_receipt"]
        for mode, (field, role) in PACKAGE["MEMBERSHIP_MODES"].items():
            receipt = {
                "schemaVersion": 1, "mode": mode,
                "draft": PACKAGE["FIXTURE_DRAFT"],
                "pending": PACKAGE["MEMBERSHIP_PENDING"],
                "wrongActorDraftAbsent": True, "wrongProfileDraftAbsent": True,
                "sameOriginMasterWriteBlocked": True, "httpRequests": 0,
                "membershipRoleFieldAvailable": field, "relatedSecurityRoleId": role,
            }
            validate(receipt, mode)
            for overrides in ({"membershipRoleFieldAvailable": not field},
                              {"relatedSecurityRoleId": 38}, {"sameOriginMasterWriteBlocked": False},
                              {"httpRequests": 1}):
                with self.subTest(mode=mode, overrides=overrides), self.assertRaises(ValueError):
                    validate({**receipt, **overrides}, mode)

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
