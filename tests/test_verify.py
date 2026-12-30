import hashlib
import json
import tempfile
import unittest
from pathlib import Path

from tools.verify import verify


def write(path, data):
    path.write_bytes(data)
    return {"path": path.name, "bytes": len(data), "sha256": hashlib.sha256(data).hexdigest()}


class IntegrityTests(unittest.TestCase):
    def setUp(self):
        directory = tempfile.TemporaryDirectory()
        self.addCleanup(directory.cleanup)
        self.root = Path(directory.name)
        (self.root / "snapshots").mkdir()
        self.snapshot = self.root / "snapshots/snapshot-00001.json"
        self.manifest = self.root / "session-manifest.json"
        self.log = self.root / "events.jsonl"
        self.name = "snapshots/snapshot-00001.json"
        common = dict(session_id="test", recorded_at_utc="2026-01-01T00:00:00Z")
        self.rows = [
            dict(common, schema_version="sdv.event.v1", sequence=n, event_type=kind, payload=data)
            for n, (kind, data) in enumerate([
                ("session_started", {}),
                ("snapshot_captured", dict(reason="session_started", path=self.name)),
                ("session_completed", dict(stop_reason="stop", snapshot_count=1)),
            ], 1)
        ]
        self.state = dict(common, schema_version="sdv.snapshot.v1", sequence=2, reason="session_started",
                          state={"game_anchor": {"world_ready": True}})
        self.seal()

    def seal(self):
        log = write(self.log, "".join(json.dumps(r) + "\n" for r in self.rows).encode())
        snap = write(self.snapshot, json.dumps(self.state).encode())
        snap["path"] = self.name
        self.manifest.write_text(json.dumps(dict(
            schema_version="sdv.session.v1", session_id="test", run_id="run", event_count=len(self.rows),
            stop_reason="stop", event_log=log, snapshots=[snap]
        )), encoding="utf-8")

    def test_sealed(self):
        self.assertEqual((3, 1), verify(self.root))

    def test_interrupted(self):
        self.manifest.unlink()
        with self.assertRaisesRegex(ValueError, "unsealed"):
            verify(self.root)

    def test_truncated(self):
        self.log.write_bytes(self.log.read_bytes()[:-10])
        with self.assertRaisesRegex(ValueError, "size"):
            verify(self.root)

    def test_same_size_corruption(self):
        self.snapshot.write_bytes(self.snapshot.read_bytes().replace(b"test", b"best"))
        with self.assertRaisesRegex(ValueError, "hash"):
            verify(self.root)

    def test_gap_with_matching_hash(self):
        self.rows[1]["sequence"] = 3
        self.seal()
        with self.assertRaisesRegex(ValueError, "sequence"):
            verify(self.root)

    def test_cross_session_snapshot(self):
        self.state["session_id"] = "other"
        self.seal()
        with self.assertRaisesRegex(ValueError, "invalid snapshot"):
            verify(self.root)

    def test_orphan_snapshot(self):
        (self.root / "snapshots/extra.json").write_bytes(b"{}")
        with self.assertRaisesRegex(ValueError, "extra"):
            verify(self.root)

    def test_redirected_path(self):
        self.name = "../other"
        self.seal()
        with self.assertRaisesRegex(ValueError, "path"):
            verify(self.root)
