"""Reads .env and environment variables. Real environment variables win."""

from __future__ import annotations

import os
from dataclasses import dataclass
from pathlib import Path

REPO_ROOT = Path(__file__).resolve().parents[3]
STATE_FILE = Path.home() / ".agentlab" / "server.json"


def _load_dotenv() -> None:
    path = REPO_ROOT / ".env"
    if not path.exists():
        return
    for line in path.read_text(encoding="utf-8-sig").splitlines():
        line = line.strip()
        if line and not line.startswith("#") and "=" in line:
            key, value = line.split("=", 1)
            os.environ.setdefault(key.strip(), value.strip().strip("\"'"))


@dataclass(frozen=True)
class Settings:
    provider: str
    local_port: int
    local_chat_model: str
    local_embed_model: str

    @property
    def local_url(self) -> str:
        return f"http://127.0.0.1:{self.local_port}"

    @property
    def is_local(self) -> bool:
        return self.provider == "local"


def require(name: str) -> str:
    value = os.environ.get(name, "")
    if not value or "<" in value:
        raise RuntimeError(f"Set {name} in your .env file (see .env.example).")
    return value


def settings() -> Settings:
    _load_dotenv()
    provider = os.environ.get("MODEL_PROVIDER", "local").lower()
    if provider not in ("local", "foundry"):
        raise RuntimeError("MODEL_PROVIDER must be 'local' or 'foundry'.")
    return Settings(
        provider=provider,
        local_port=int(os.environ.get("LOCAL_PORT", "5273")),
        local_chat_model=os.environ.get("LOCAL_CHAT_MODEL", "qwen2.5-1.5b"),
        local_embed_model=os.environ.get("LOCAL_EMBED_MODEL", "qwen3-embedding-0.6b"),
    )
