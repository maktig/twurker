#!/bin/bash
# Checks shared/strings.json against both apps: every label key the code uses exists (for its
# platform), and every key in the file is used somewhere. Run after editing labels; release.sh runs it too.
set -euo pipefail
cd "$(dirname "$0")/.."
python3 - <<'PY'
import json, re, sys, pathlib

table = json.loads(pathlib.Path("shared/strings.json").read_text())
table.pop("_comment", None)
apps = {"mac": ("mac/Sources", ".swift"), "windows": ("windows/src", ".cs")}
call = re.compile(r'\bL\.[tT]\(\s*"([^"]+)"|\bInfoLabel\(\s*"([^"]+)"|\bL\.[tT]\([^"()]*(?:\([^()]*\))?[^"()]*\?\s*"([^"]+)"\s*:\s*"([^"]+)"')
problems, used = [], set()
for platform, (root, ext) in apps.items():
    for path in pathlib.Path(root).rglob("*" + ext):
        if "/bin/" in str(path) or "/obj/" in str(path):
            continue
        for m in call.finditer(path.read_text()):
            keys = [k for k in m.groups() if k]
            if m.group(2):
                keys.append(m.group(2) + ".info")
            for key in keys:
                used.add(key)
                value = table.get(key)
                if value is None or (isinstance(value, dict) and platform not in value):
                    problems.append(f"{path}: no {platform} label for {key}")
for key, value in table.items():
    if isinstance(value, dict) and set(value) != {"mac", "windows"}:
        problems.append(f"strings.json: {key} needs exactly a mac and a windows value")
    if key not in used:
        problems.append(f"strings.json: {key} isn't used by either app")
if problems:
    print("\n".join(problems))
    sys.exit(1)
print(f"strings.json OK: {len(table)} labels")
PY
