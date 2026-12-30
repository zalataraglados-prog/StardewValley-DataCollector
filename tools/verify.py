"""Verify a sealed Stardew Data Collector session. Python 3.10+, standard library only."""
import argparse
import hashlib
import json
import sys
from pathlib import Path


def check(ok, message):
    if not ok:
        raise ValueError(message)


def verify(root: Path):
    def listed(entry, name):
        check(entry["path"] == name, f"unexpected path for {name}")
        path = root / name
        check(not path.is_symlink() and path.resolve().is_relative_to(root), "unsafe path")
        check(path.stat().st_size == entry["bytes"], f"size mismatch: {name}")
        digest = hashlib.sha256()
        with path.open("rb") as stream:
            while block := stream.read(1024 * 1024):
                digest.update(block)
        check(digest.hexdigest() == entry["sha256"], f"hash mismatch: {name}")
        return path

    root = root.resolve()
    manifest = root / "session-manifest.json"
    check(manifest.is_file() and not manifest.is_symlink(), "missing manifest or unsealed session")
    m = json.loads(manifest.read_bytes())
    sid = m["session_id"]
    check(m["schema_version"] == "sdv.session.v1" and sid and m["run_id"], "invalid session")
    check(not (root / "snapshots").is_symlink(), "unsafe snapshots folder")
    log = listed(m["event_log"], "events.jsonl")
    snaps = m["snapshots"]
    count = seen = 0
    with log.open("rb") as stream:
        for count, line in enumerate(stream, 1):
            row = json.loads(line)
            check(row["schema_version"] == "sdv.event.v1" and row["session_id"] == sid
                  and row["sequence"] == count, f"invalid event or sequence at line {count}")
            kind = row["event_type"]
            check((kind == "session_started") == (count == 1), "bad start")
            check((kind == "session_completed") == (count == m["event_count"]), "bad end")
            payload = row["payload"]
            if kind == "session_completed":
                check(payload["snapshot_count"] == seen and payload["stop_reason"] == m["stop_reason"],
                      "inconsistent completion")
            if kind == "snapshot_captured":
                name = f"snapshots/snapshot-{seen+1:05}.json"
                check(payload["path"] == name, f"bad snapshot link at line {count}")
                snap = json.loads(listed(snaps[seen], name).read_bytes())
                check(snap["schema_version"] == "sdv.snapshot.v1" and snap["session_id"] == sid
                      and snap["sequence"] == count and snap["recorded_at_utc"] == row["recorded_at_utc"]
                      and snap["reason"] == payload["reason"] and snap["state"]["game_anchor"]["world_ready"]
                      and (seen > 0 or snap["reason"] == "session_started"), f"invalid snapshot: {name}")
                seen += 1
    check(count == m["event_count"] and count >= 3, "incomplete stream")
    check(seen == len(snaps) > 0, "snapshot count mismatch")
    check(len(list((root / "snapshots").iterdir())) == seen, "extra snapshot files")
    return count, seen


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("session", type=Path, nargs="+")
    failed = False
    for root in parser.parse_args().session:
        try:
            events, snapshots = verify(root)
            print(f"OK {root.name}: {events} events, {snapshots} snapshots")
        except (OSError, ValueError, KeyError, TypeError, IndexError, AttributeError, RecursionError) as exc:
            failed = True
            print(f"FAIL {root.name}: {exc}", file=sys.stderr)
    return int(failed)


if __name__ == "__main__":
    sys.exit(main())
