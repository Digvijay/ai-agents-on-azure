"""A tiny remote runbook agent that speaks A2A (lesson 15).

A2A_TOKEN=<any secret> python agent_server.py --port 8110
A2A_TOKEN_OTHER adds a second caller, to show that callers cannot read each other's tasks.
"""

import argparse
import os
import secrets

import uvicorn
from a2a.helpers import new_task_from_user_message, new_text_part
from a2a.server.agent_execution import AgentExecutor, RequestContext
from a2a.server.events import EventQueue
from a2a.server.request_handlers import DefaultRequestHandler
from a2a.server.routes import create_agent_card_routes, create_jsonrpc_routes
from a2a.server.tasks import InMemoryTaskStore, TaskUpdater
from a2a.types import (
    AgentCapabilities,
    AgentCard,
    AgentInterface,
    AgentSkill,
    HTTPAuthSecurityScheme,
    SecurityRequirement,
    SecurityScheme,
    StringList,
)
from agent_framework import Agent
from starlette.applications import Starlette
from starlette.authentication import AuthCredentials, AuthenticationBackend, AuthenticationError, SimpleUser
from starlette.middleware import Middleware
from starlette.middleware.authentication import AuthenticationMiddleware
from starlette.responses import PlainTextResponse

from agentlab import chat_client, opsdesk, options

ASK_BACK = "Which symptom do you see? For example: high latency, certificate errors or delayed emails."


class RunbookAgent(AgentExecutor):
    def __init__(self) -> None:
        self.agent = Agent(
            client=chat_client(),
            instructions="Answer only from the runbook. At most three short sentences.",
        )

    async def execute(self, context: RequestContext, event_queue: EventQueue) -> None:
        task = context.current_task
        if task is None:  # the first message of a conversation creates the task
            task = new_task_from_user_message(context.message)
            await event_queue.enqueue_event(task)
        updater = TaskUpdater(event_queue, task.id, task.context_id)
        await updater.start_work()

        question = context.get_user_input()[:1000]
        matches = opsdesk.search_runbooks(question)
        if not matches:
            await updater.requires_input(updater.new_agent_message([new_text_part(ASK_BACK)]))
            return

        best = matches[0]
        prompt = f"Runbook:\n{best['text']}\n\nQuestion: {question}"
        artifact_id, held, started = f"{task.id}-answer", "", False

        async def send(text: str, last: bool) -> None:
            nonlocal started
            await updater.add_artifact(
                [new_text_part(text)], artifact_id, best["runbook"], append=started, last_chunk=last
            )
            started = True

        # One chunk is held back so that the final one can be marked as last.
        async for update in self.agent.run(prompt, stream=True, options=options(150)):
            if update.text:
                if held:
                    await send(held, last=False)
                held = update.text
        await send(held or "No answer.", last=True)
        await updater.complete()

    async def cancel(self, context: RequestContext, event_queue: EventQueue) -> None:
        await TaskUpdater(event_queue, context.task_id, context.context_id).cancel()


class BearerToken(AuthenticationBackend):
    """One secret token per caller. The caller's name decides which tasks they can see."""

    def __init__(self, callers: dict[str, str]) -> None:
        self.callers = {name: f"Bearer {token}".encode() for name, token in callers.items()}

    async def authenticate(self, conn):
        if conn.url.path.startswith("/.well-known/"):
            return None  # the agent card is public so that clients can learn how to sign in
        given = conn.headers.get("authorization", "").encode()
        for name, expected in self.callers.items():
            if secrets.compare_digest(given, expected):
                return AuthCredentials(["authenticated"]), SimpleUser(name)
        raise AuthenticationError("Missing or wrong token.")


def build_app(port: int, callers: dict[str, str]) -> Starlette:
    card = AgentCard(
        name="Runbook agent",
        description="Answers operations questions from the Contoso runbooks.",
        version="1.0.0",
        supported_interfaces=[
            AgentInterface(url=f"http://127.0.0.1:{port}/a2a", protocol_binding="JSONRPC", protocol_version="1.0")
        ],
        capabilities=AgentCapabilities(streaming=True),
        default_input_modes=["text/plain"],
        default_output_modes=["text/plain"],
        skills=[
            AgentSkill(
                id="runbook-lookup",
                name="Runbook lookup",
                description="Finds the right runbook and summarises the next steps.",
                tags=["operations", "runbooks"],
                examples=["Checkout has high latency. What should I do?"],
            )
        ],
        security_schemes={"bearer": SecurityScheme(http_auth_security_scheme=HTTPAuthSecurityScheme(scheme="Bearer"))},
        security_requirements=[SecurityRequirement(schemes={"bearer": StringList()})],
    )
    handler = DefaultRequestHandler(RunbookAgent(), InMemoryTaskStore(), card)
    return Starlette(
        routes=create_agent_card_routes(card) + create_jsonrpc_routes(handler, "/a2a"),
        middleware=[
            Middleware(
                AuthenticationMiddleware,
                backend=BearerToken(callers),
                on_error=lambda conn, error: PlainTextResponse(str(error), status_code=401),
            )
        ],
    )


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--port", type=int, default=8110)
    args = parser.parse_args()
    token = os.environ.get("A2A_TOKEN")
    if not token:
        raise SystemExit("Set the A2A_TOKEN environment variable.")
    callers = {"ops-desk": token}
    if other := os.environ.get("A2A_TOKEN_OTHER"):
        callers["another-team"] = other
    uvicorn.run(build_app(args.port, callers), host="127.0.0.1", port=args.port, log_level="warning")
