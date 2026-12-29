"""The release gate on this machine: start the agent with the local model and run gate.py against it.

Needs the course dev container (or Foundry Local and requirements.txt installed). No Azure.

  python lessons/21-deploy-operate/ci/local_gate.py
"""

from __future__ import annotations

import os
import subprocess
import sys
import time
import urllib.request
from pathlib import Path

LESSON = Path(__file__).resolve().parents[1]
ROOT = LESSON.parents[1]
AGENT = LESSON / "hosted" / "src" / "opsdesk-agent"
# Outside the repository, so it never ends up in a commit or an upload.
VENV = Path.home() / ".agentlab" / "gate-venv"
PYTHON = VENV / ("Scripts/python.exe" if os.name == "nt" else "bin/python")
URL = "http://127.0.0.1:8088"


def ready() -> bool:
    try:
        urllib.request.urlopen(f"{URL}/readiness", timeout=5).close()
        return True
    except OSError:
        return False


def main() -> int:
    if ready():
        raise SystemExit("Something already answers on port 8088. Stop it first, or the gate would test it.")
    subprocess.run([sys.executable, "-m", "agentlab.server", "start"], check=True)

    # The hosting adapter gets its own environment, so it cannot clash with the course packages.
    if not PYTHON.exists():
        subprocess.run([sys.executable, "-m", "venv", VENV], check=True)
    subprocess.run([PYTHON, "-m", "pip", "install", "--quiet", "-r", AGENT / "requirements.txt"], check=True)

    env = {**os.environ, "MODEL_PROVIDER": "local", "PYTHONPATH": str(ROOT / "shared" / "python")}
    env.pop("FOUNDRY_PROJECT_ENDPOINT", None)
    log = VENV / "agent.log"
    with log.open("w", encoding="utf-8") as output:
        server = subprocess.Popen([PYTHON, AGENT / "main.py"], env=env, stdout=output, stderr=subprocess.STDOUT)
    try:
        deadline = time.monotonic() + 180
        while not ready():
            if server.poll() is not None or time.monotonic() > deadline:
                print(log.read_text(encoding="utf-8", errors="replace"))
                return 1
            time.sleep(2)
        return subprocess.run([sys.executable, LESSON / "gate.py", "--url", f"{URL}/responses"]).returncode
    finally:
        server.terminate()
        server.wait(timeout=30)


if __name__ == "__main__":
    sys.exit(main())
