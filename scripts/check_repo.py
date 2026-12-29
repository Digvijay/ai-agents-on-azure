"""Offline repository checks: relative links, lesson completeness, notebooks and forbidden characters.

Usage: python scripts/check_repo.py
"""

import json
import re
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
SKIP = {".git", "bin", "obj", ".venv", "__pycache__"}
TEXT = {".md", ".py", ".cs", ".json", ".ipynb", ".props", ".yml", ".yaml", ".bicep"}
LINK = re.compile(r"\[[^\]]*\]\(([^)\s]+)\)")
problems = []


def files():
    for path in ROOT.rglob("*"):
        if path.is_file() and path.suffix in TEXT and not SKIP & set(path.parts):
            yield path


for path in files():
    text = path.read_text(encoding="utf-8-sig")
    name = path.relative_to(ROOT)
    if "\u2014" in text or "\\u2014" in text and path.suffix == ".ipynb":
        problems.append(f"{name}: contains an em-dash")
    if path.suffix == ".md":
        prose = re.sub(r"```.*?```|`[^`\n]*`", "", text, flags=re.S)
        for target in LINK.findall(prose):
            if re.match(r"[a-z]+:|#", target):
                continue
            if not (path.parent / target.split("#")[0]).exists():
                problems.append(f"{name}: broken link {target}")
    if path.suffix == ".ipynb":
        try:
            cells = json.loads(text)["cells"]
        except (ValueError, KeyError):
            problems.append(f"{name}: not a valid notebook")
        else:
            if any(c.get("outputs") for c in cells):
                problems.append(f"{name}: commit notebooks without outputs")

for lesson in sorted((ROOT / "lessons").iterdir()):
    for required in ("README.md", "notebook.ipynb", "app.cs"):
        if lesson.is_dir() and not (lesson / required).exists():
            problems.append(f"lessons/{lesson.name}: missing {required}")

print("\n".join(problems) or "Repository checks passed.")
sys.exit(1 if problems else 0)
