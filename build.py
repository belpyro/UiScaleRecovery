#!/usr/bin/env python3
"""Build, regression-test, and optionally install UI Scale Recovery for KSP 1.12.5."""
import argparse
from datetime import datetime, timezone
import hashlib
import json
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

PROJECT = Path(__file__).resolve().parent
REFERENCES = (
    "Assembly-CSharp", "UnityEngine.CoreModule", "UnityEngine.UIModule", "UnityEngine.UI",
    "UnityEngine.InputLegacyModule", "UnityEngine.TextRenderingModule", "UnityEngine.AnimationModule",
)


def build(game, install):
    managed = next((game / suffix for suffix in (
        "KSP_x64_Data/Managed", "KSP_Data/Managed", "KSP.app/Contents/Resources/Data/Managed"
    ) if (game / suffix / "Assembly-CSharp.dll").is_file()), None)
    if managed is None:
        raise SystemExit("Assembly-CSharp.dll not found in the supplied KSP installation.")
    flags = ["mcs", "-sdk:4.8", "-langversion:7.2", "-warnaserror", "-optimize+"]
    sources = sorted((PROJECT / "src").glob("*.cs"))
    with tempfile.TemporaryDirectory(prefix="ui-scale-recovery-") as scratch:
        scratch = Path(scratch)
        tests = scratch / "RecoveryTests.exe"
        subprocess.run([*flags, f"-out:{tests}", *sources,
                        *sorted((PROJECT / "tests").glob("*.cs"))], check=True)
        subprocess.run(["mono", tests], check=True)
        plugin = scratch / "UiScaleRecovery.dll"
        subprocess.run([*flags, "-target:library", f"-out:{plugin}",
                        *(f"-r:{managed / (name + '.dll')}" for name in REFERENCES), *sources], check=True)
        package = scratch / "package"
        shutil.copytree(PROJECT / "GameData/UiScaleRecovery", package)
        (package / "Plugins").mkdir()
        shutil.copy2(plugin, package / "Plugins" / plugin.name)
        shutil.copy2(PROJECT / "README.md", package / "README.md")
        output = PROJECT / "dist/GameData/UiScaleRecovery"
        shutil.copytree(package, output, dirs_exist_ok=True)

    subprocess.run([sys.executable, PROJECT / "scripts/package.py"], check=True)
    print(f"Built: {output}")
    if install:
        destination = game / "GameData/UiScaleRecovery"
        backup = PROJECT / "install-backups" / datetime.now(timezone.utc).strftime("%Y%m%dT%H%M%S%fZ")
        records = []
        # Replace the assembly first, so a running game's file lock is detected
        # before any of the companion resources are updated.
        files = sorted((p for p in output.rglob("*") if p.is_file()), key=lambda p: (p.suffix != ".dll", str(p)))
        for source in files:
            relative = source.relative_to(output)
            target = destination / relative
            if relative == Path("PluginData/settings.cfg") and target.exists():
                print(f"Preserved settings: {target}")
                continue
            if target.exists():
                saved = backup / relative
                saved.parent.mkdir(parents=True, exist_ok=True)
                shutil.copy2(target, saved)
            target.parent.mkdir(parents=True, exist_ok=True)
            expected = hashlib.sha256(source.read_bytes()).hexdigest()
            # Avoid truncating the installed assembly if an SMB/Windows lock or
            # network failure rejects the final replacement.
            with tempfile.NamedTemporaryFile(prefix="." + target.name + "-", suffix=".tmp",
                                             dir=target.parent, delete=False) as staging:
                staged = Path(staging.name)
            try:
                shutil.copy2(source, staged)
                if hashlib.sha256(staged.read_bytes()).hexdigest() != expected:
                    raise SystemExit(f"Staged file verification failed: {target}")
                staged.replace(target)
            except OSError as error:
                raise SystemExit(f"Unable to replace {target}. Close KSP and retry installation. {error}") from error
            finally:
                staged.unlink(missing_ok=True)
            actual = hashlib.sha256(target.read_bytes()).hexdigest()
            if expected != actual:
                raise SystemExit(f"Installed file verification failed: {target}")
            records.append({"path": str(relative), "sha256": actual})
        manifest = PROJECT / "dist/install-manifest.json"
        manifest.write_text(json.dumps({"destination": str(destination), "files": records}, indent=2) + "\n")
        print(f"Installed and verified: {destination}")
        if backup.exists():
            print(f"Previous files backed up: {backup}")


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--ksp-root", type=Path, required=True)
    parser.add_argument("--install", action="store_true")
    args = parser.parse_args()
    build(args.ksp_root.resolve(), args.install)
