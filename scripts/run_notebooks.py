"""Run every lesson notebook from top to bottom and report failures. Outputs are not saved.

Usage: python scripts/run_notebooks.py [--show] [lesson-folder-name ...]
"""

import sys
import time
from pathlib import Path

import nbformat
from nbclient import NotebookClient

root = Path(__file__).resolve().parents[1] / "lessons"
show = "--show" in sys.argv
wanted = [a for a in sys.argv[1:] if a != "--show"]
failed = []
for path in sorted(root.glob("*/notebook.ipynb")):
    if wanted and path.parent.name not in wanted:
        continue
    notebook = nbformat.read(path, as_version=4)
    started = time.monotonic()
    try:
        NotebookClient(notebook, timeout=1800, resources={"metadata": {"path": str(path.parent)}}).execute()
        print(f"PASS {path.parent.name} ({time.monotonic() - started:.0f}s)", flush=True)
        if show:
            for cell in notebook.cells:
                for output in cell.get("outputs", []):
                    print(output.get("text", output.get("data", "")))
    except Exception as error:  # report every notebook, then fail at the end
        failed.append(path.parent.name)
        print(f"FAIL {path.parent.name}\n{str(error)[-3000:]}", flush=True)
sys.exit(1 if failed else 0)
