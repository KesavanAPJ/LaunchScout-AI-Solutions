"""LaunchScout AI service: FastAPI wrapper around the CrewAI competitor research crew.

Run:  uvicorn app.main:app --port 8000
Docs: http://localhost:8000/docs
"""
import logging

from fastapi import FastAPI, HTTPException, Query, Response, status

from app import config
from app.jobs import store
from app.pdf import markdown_to_pdf
from app.schemas import (
    JobCreated,
    JobStatus,
    PdfRequest,
    ReportResponse,
    ResearchRequest,
)

logging.basicConfig(level=logging.INFO, format="%(asctime)s %(levelname)s %(name)s: %(message)s")

app = FastAPI(
    title="LaunchScout AI Service",
    version="1.0.0",
    description="Four CrewAI agents research competitors for a business idea and write a report.",
)


@app.get("/health")
def health() -> dict:
    return {
        "status": "ok",
        "model": config.MODEL,
        "gemini_key_loaded": bool(config.GEMINI_API_KEY),
        "search_provider": config.SEARCH_PROVIDER,
    }


@app.post("/api/research", response_model=JobCreated, status_code=status.HTTP_202_ACCEPTED)
def start_research(req: ResearchRequest) -> JobCreated:
    if not config.GEMINI_API_KEY:
        raise HTTPException(status.HTTP_503_SERVICE_UNAVAILABLE, "GEMINI_API_KEY is not set in ai-service/.env")
    job = store.create(req)
    return JobCreated(job_id=job.job_id, status=job.status)


@app.get("/api/research/{job_id}", response_model=JobStatus)
def research_status(job_id: str, since: int = Query(0, ge=0, description="Return steps after this seq number")) -> JobStatus:
    job = _get_job(job_id)
    with job.lock:
        steps = [s for s in job.steps if s.seq > since]
        total = len(job.steps)
    return JobStatus(
        job_id=job.job_id,
        status=job.status,
        current_agent=job.current_agent,
        total_steps=total,
        steps=steps,
        error=job.error,
        created_at=job.created_at,
        finished_at=job.finished_at,
    )


@app.get("/api/research/{job_id}/report", response_model=ReportResponse)
def research_report(job_id: str) -> ReportResponse:
    job = _get_job(job_id)
    if job.status != "completed":
        raise HTTPException(status.HTTP_409_CONFLICT, f"Report not ready, job is {job.status}")
    strategy = job.strategy
    return ReportResponse(
        job_id=job.job_id,
        markdown=job.markdown,
        competitors=strategy.competitors if strategy else [],
        market_gap=strategy.market_gap if strategy else "",
        positioning=strategy.positioning if strategy else "",
    )


@app.post("/api/pdf", response_class=Response)
def render_pdf(req: PdfRequest) -> Response:
    try:
        pdf = markdown_to_pdf(req.markdown, req.title)
    except RuntimeError as exc:
        raise HTTPException(status.HTTP_500_INTERNAL_SERVER_ERROR, str(exc)) from exc
    return Response(content=pdf, media_type="application/pdf")


def _get_job(job_id: str):
    job = store.get(job_id)
    if job is None:
        raise HTTPException(status.HTTP_404_NOT_FOUND, "Job not found (the AI service may have restarted)")
    return job
