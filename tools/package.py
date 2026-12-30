"""Package only the mod entry assembly and SMAPI manifest after a Release build."""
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
with zipfile.ZipFile(target, "w", compression=zipfile.ZIP_DEFLATED) as archive:
    for name in ("manifest.json", "StardewDataCollector.dll"):
        archive.writestr(f"StardewDataCollector/{name}", (build / name).read_bytes())
digest = hashlib.sha256(target.read_bytes()).hexdigest()
target.with_suffix(".zip.sha256").write_text(f"{digest}  {target.name}\n", encoding="ascii")
print(target.name, digest)
