"""In-memory job store: runs each crew in a worker thread and records live progress.

The .NET app polls the status endpoint and keeps the permanent copy in SQL Server,
so jobs here only need to live as long as this process.
"""
import json
import logging
import re
import threading
import uuid
from concurrent.futures import ThreadPoolExecutor
from dataclasses import dataclass, field
from datetime import datetime, timezone
from typing import Any, Optional

from app import config
from app.crew import AGENT_NAMES, build_crew
from app.schemas import AgentStep, ResearchRequest, StrategyOutput

log = logging.getLogger("launchscout.jobs")


def _now() -> datetime:
    return datetime.now(timezone.utc)


def _short(text: Any, limit: int) -> str:
    s = " ".join(str(text or "").split())
    return s if len(s) <= limit else s[: limit - 3] + "..."


def describe_step(step: Any) -> str:
    """Turn a CrewAI AgentAction / AgentFinish into one readable log line."""
    tool = getattr(step, "tool", None)
    if tool:
        msg = f"Used {tool}: {_short(getattr(step, 'tool_input', ''), 140)}"
        result = getattr(step, "result", None)
        if result:
            msg += f" -> {_short(result, 160)}"
        return msg
    output = getattr(step, "output", None)
    if output is not None:
        return "Finished: " + _short(output, 200)
    thought = getattr(step, "thought", "") or getattr(step, "text", "")
    return _short(thought, 200) or "Thinking..."


@dataclass
class Job:
    job_id: str
    request: ResearchRequest
    status: str = "queued"
    current_agent: Optional[str] = None
    steps: list[AgentStep] = field(default_factory=list)
    error: Optional[str] = None
    created_at: datetime = field(default_factory=_now)
    finished_at: Optional[datetime] = None
    markdown: str = ""
    strategy: Optional[StrategyOutput] = None
    tasks_done: int = 0
    lock: threading.Lock = field(default_factory=threading.Lock, repr=False)

    def add_step(self, agent: str, message: str) -> None:
        with self.lock:
            self.steps.append(
                AgentStep(seq=len(self.steps) + 1, agent=agent, message=message, timestamp=_now())
            )


class JobStore:
    def __init__(self) -> None:
        self._jobs: dict[str, Job] = {}
        self._lock = threading.Lock()
        self._pool = ThreadPoolExecutor(max_workers=config.MAX_CONCURRENT_JOBS, thread_name_prefix="crew")

    def create(self, req: ResearchRequest) -> Job:
        job = Job(job_id=uuid.uuid4().hex[:12], request=req)
        with self._lock:
            self._jobs[job.job_id] = job
        job.add_step("System", "Research queued.")
        self._pool.submit(self._run, job)
        return job

    def get(self, job_id: str) -> Optional[Job]:
        with self._lock:
            return self._jobs.get(job_id)

    # ------------------------------------------------------------------ worker
    def _run(self, job: Job) -> None:
        job_dir = config.OUTPUT_DIR / job.job_id
        job_dir.mkdir(parents=True, exist_ok=True)
        report_path = job_dir / "report.md"

        def on_step(agent_name: str, step: Any) -> None:
            job.current_agent = agent_name
            job.add_step(agent_name, describe_step(step))

        def on_task_done(_output: Any) -> None:
            finished = AGENT_NAMES[job.tasks_done]
            job.tasks_done += 1
            job.add_step(finished, "Task complete.")
            if job.tasks_done < len(AGENT_NAMES):
                job.current_agent = AGENT_NAMES[job.tasks_done]
                job.add_step(job.current_agent, "Started working.")

        try:
            job.status = "running"
            job.current_agent = AGENT_NAMES[0]
            job.add_step("System", f"Crew started with model {config.MODEL}, search: {config.SEARCH_PROVIDER}.")
            job.add_step(AGENT_NAMES[0], "Started working.")

            crew, tasks = build_crew(job.request, on_step, on_task_done, report_path)
            result = crew.kickoff()

            job.markdown = clean_markdown(getattr(result, "raw", "") or _read(report_path))
            report_path.write_text(job.markdown, encoding="utf-8")
            job.strategy = _strategy_from(tasks[2].output)
            (job_dir / "strategy.json").write_text(
                job.strategy.model_dump_json(indent=2) if job.strategy else "{}", encoding="utf-8"
            )

            job.current_agent = None
            job.finished_at = _now()
            job.status = "completed"
            job.add_step("System", "Report ready.")
        except Exception as exc:  # report every failure to the caller
            log.exception("Job %s failed", job.job_id)
            job.error = f"{type(exc).__name__}: {exc}"
            job.finished_at = _now()
            job.status = "failed"
            job.add_step("System", f"Failed: {_short(job.error, 300)}")


def clean_markdown(text: str) -> str:
    """Strip ```markdown fences that LLMs sometimes wrap around the whole report."""
    text = text.strip()
    match = re.match(r"^```(?:markdown|md)?\s*\n(.*)\n```$", text, re.DOTALL)
    return (match.group(1) if match else text).strip() + "\n"


def _read(path) -> str:
    try:
        return path.read_text(encoding="utf-8")
    except OSError:
        return ""


def _strategy_from(task_output: Any) -> Optional[StrategyOutput]:
    if task_output is None:
        return None
    if isinstance(getattr(task_output, "pydantic", None), StrategyOutput):
        return task_output.pydantic
    raw = getattr(task_output, "raw", "") or ""
    match = re.search(r"\{.*\}", raw, re.DOTALL)
    if not match:
        return None
    try:
        return StrategyOutput.model_validate(json.loads(match.group(0)))
    except (ValueError, TypeError):
        return None


store = JobStore()
