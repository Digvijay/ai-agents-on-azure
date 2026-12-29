"""Runs Foundry Local as one OpenAI-compatible endpoint shared by Python and .NET.

Usage: python -m agentlab.server [pull|start|run|stop|status]
"""

from __future__ import annotations

import json
import os
import signal
import subprocess
import sys
import threading
import time
import urllib.request

from .config import STATE_FILE, Settings, settings

LOG_FILE = STATE_FILE.with_name("server.log")


def read_state(cfg: Settings) -> dict | None:
    """Return the server state if a healthy server matches the current settings."""
    try:
        state = json.loads(STATE_FILE.read_text(encoding="utf-8"))
        urllib.request.urlopen(f"{state['url']}/v1/models", timeout=5).close()
    except (OSError, ValueError, KeyError):
        return None
    wanted = {cfg.local_chat_model, cfg.local_embed_model}
    if state["url"] != cfg.local_url or not wanted <= state["models"].keys():
        return None
    return state


def _manager(cfg: Settings):
    from foundry_local_sdk import Configuration, FoundryLocalManager

    FoundryLocalManager.initialize(
        Configuration(app_name="agentlab", web=Configuration.WebService(urls=cfg.local_url))
    )
    return FoundryLocalManager.instance


def _download(manager, alias: str):
    model = manager.catalog.get_model(alias)
    if model is None:
        raise SystemExit(f"Unknown Foundry Local model alias: {alias}")
    if not model.is_cached:
        print(f"Downloading {alias} (first time only)...", flush=True)
        model.download()
    return model


def pull() -> None:
    cfg = settings()
    manager = _manager(cfg)
    for alias in (cfg.local_chat_model, cfg.local_embed_model):
        _download(manager, alias)
    print("Models are ready.")


def run() -> None:
    cfg = settings()
    manager = _manager(cfg)
    ids = {}
    for alias in (cfg.local_chat_model, cfg.local_embed_model):
        model = _download(manager, alias)
        model.load()
        ids[alias] = model.id
    manager.start_web_service()
    STATE_FILE.parent.mkdir(parents=True, exist_ok=True)
    STATE_FILE.write_text(
        json.dumps({"url": cfg.local_url, "pid": os.getpid(), "models": ids}), encoding="utf-8"
    )
    print(f"Serving {ids} on {cfg.local_url}/v1", flush=True)
    stop_requested = threading.Event()
    signal.signal(signal.SIGTERM, lambda *_: stop_requested.set())
    try:
        while not stop_requested.wait(1):
            pass
    finally:
        STATE_FILE.unlink(missing_ok=True)


def start(timeout: int = 900) -> dict:
    """Start the server in the background (if needed) and wait until it answers."""
    cfg = settings()
    if state := read_state(cfg):
        return state
    stop()
    STATE_FILE.parent.mkdir(parents=True, exist_ok=True)
    detach = (
        {"creationflags": subprocess.CREATE_NEW_PROCESS_GROUP | subprocess.CREATE_NO_WINDOW}
        if os.name == "nt"
        else {"start_new_session": True}
    )
    with LOG_FILE.open("w", encoding="utf-8") as log:
        process = subprocess.Popen(
            [sys.executable, "-m", "agentlab.server", "run"],
            stdout=log,
            stderr=subprocess.STDOUT,
            stdin=subprocess.DEVNULL,
            **detach,
        )
    deadline = time.monotonic() + timeout
    while time.monotonic() < deadline:
        if state := read_state(cfg):
            print(f"Local model server is ready at {state['url']}/v1")
            return state
        if process.poll() is not None:
            break
        time.sleep(1)
    tail = "\n".join(LOG_FILE.read_text(encoding="utf-8", errors="replace").splitlines()[-20:])
    raise RuntimeError(f"Local model server did not start. Log ({LOG_FILE}):\n{tail}")


def stop() -> None:
    try:
        pid = json.loads(STATE_FILE.read_text(encoding="utf-8"))["pid"]
        os.kill(pid, signal.SIGTERM)
    except (OSError, ValueError, KeyError):
        pass
    else:
        time.sleep(2)
    STATE_FILE.unlink(missing_ok=True)


def status() -> None:
    state = read_state(settings())
    print(json.dumps(state, indent=2) if state else "Not running.")


if __name__ == "__main__":
    commands = {"pull": pull, "start": start, "run": run, "stop": stop, "status": status}
    command = sys.argv[1] if len(sys.argv) > 1 else "start"
    if command not in commands:
        raise SystemExit(__doc__)
    commands[command]()
