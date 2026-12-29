"""One way to reach a model, whether it runs locally or in Microsoft Foundry."""

from __future__ import annotations

import asyncio
import os
from functools import lru_cache
from typing import Any

from openai import OpenAI

from .config import require, settings


def _foundry_credential():
    if key := os.environ.get("FOUNDRY_API_KEY"):
        return key
    from azure.identity import DefaultAzureCredential, get_bearer_token_provider

    return get_bearer_token_provider(DefaultAzureCredential(), "https://ai.azure.com/.default")


def _connection() -> dict[str, Any]:
    """Return base_url, api_key, chat and embed model names for the active provider."""
    cfg = settings()
    if cfg.is_local:
        # Imported here so that "python -m agentlab.server" does not load the module twice.
        from . import server

        state = server.start()
        return {
            "base_url": f"{state['url']}/v1",
            "api_key": "local",
            "chat": state["models"][cfg.local_chat_model],
            "embed": state["models"][cfg.local_embed_model],
        }
    return {
        "base_url": require("FOUNDRY_BASE_URL"),
        "api_key": _foundry_credential(),
        "chat": require("FOUNDRY_CHAT_MODEL"),
        "embed": os.environ.get("FOUNDRY_EMBED_MODEL", ""),
    }


@lru_cache(maxsize=None)
def _cached_client(base_url: str, api_key: Any) -> OpenAI:
    return OpenAI(base_url=base_url, api_key=api_key, timeout=600)


def openai_client() -> OpenAI:
    conn = _connection()
    return _cached_client(conn["base_url"], conn["api_key"])


def chat_model() -> str:
    return _connection()["chat"]


def embed_model() -> str:
    model = _connection()["embed"]
    if not model:
        raise RuntimeError("Set FOUNDRY_EMBED_MODEL in your .env file.")
    return model


def chat_client(**kwargs: Any):
    """A Microsoft Agent Framework chat client for the active provider."""
    from agent_framework_openai import OpenAIChatCompletionClient

    conn = _connection()
    api_key = conn["api_key"]
    if callable(api_key):
        # Agent Framework is async, so the (blocking) Entra ID token provider must be awaitable.
        sync_provider = api_key

        async def api_key() -> str:
            return await asyncio.to_thread(sync_provider)

    return OpenAIChatCompletionClient(
        model=conn["chat"], base_url=conn["base_url"], api_key=api_key, **kwargs
    )


def options(max_tokens: int = 500) -> dict[str, Any]:
    """Generation settings that work on both providers."""
    if settings().is_local:
        return {"temperature": 0, "max_completion_tokens": max_tokens}
    # Reasoning models accept only the default temperature, and spend output tokens on thinking
    # before they answer. A small limit makes the request fail, so keep a generous floor.
    return {"max_completion_tokens": max(max_tokens * 4, 2000)}


def ask(prompt: str, system: str | None = None, max_tokens: int = 500) -> str:
    """Send one prompt and return the reply text."""
    messages = [{"role": "system", "content": system}] if system else []
    messages.append({"role": "user", "content": prompt})
    response = openai_client().chat.completions.create(
        model=chat_model(), messages=messages, **options(max_tokens)
    )
    return response.choices[0].message.content or ""


def embed(texts: list[str]) -> list[list[float]]:
    response = openai_client().embeddings.create(model=embed_model(), input=texts)
    return [item.embedding for item in response.data]
