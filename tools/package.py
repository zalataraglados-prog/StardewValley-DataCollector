"""Package the release assembly, SMAPI manifest and distribution terms."""
import hashlib
import json
import zipfile
from pathlib import Path

root = Path(__file__).resolve().parents[1]
build = root / "src/bin/Release/net6.0"
metadata = (root / "src/manifest.json").read_bytes()
if (build / "manifest.json").read_bytes() != metadata:
    raise SystemExit("Manifest changed. Rebuild before packaging.")
version = json.loads(metadata)["Version"]
target = root / "artifacts" / f"StardewDataCollector-{version}.zip"
target.parent.mkdir(exist_ok=True)


def add(name, data):
    # Stable timestamps and permissions keep repeat package builds comparable.
    info = zipfile.ZipInfo(f"StardewDataCollector/{name}")
    info.create_system = 3
    info.external_attr = 0o100644 << 16
    archive.writestr(info, data, compress_type=zipfile.ZIP_DEFLATED)


with zipfile.ZipFile(target, "w") as archive:
    for name in ("manifest.json", "StardewDataCollector.dll"):
        add(name, (build / name).read_bytes())
    add("LICENSE.txt", (root / "LICENSE").read_bytes())
digest = hashlib.sha256(target.read_bytes()).hexdigest()
target.with_suffix(".zip.sha256").write_text(f"{digest}  {target.name}\n", encoding="ascii")
print(target.name, digest)
