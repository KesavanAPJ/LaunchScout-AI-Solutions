"""Request / response models shared by the API and the crew."""
from datetime import datetime
from typing import Literal, Optional

from pydantic import BaseModel, Field

JobState = Literal["queued", "running", "completed", "failed"]


class ResearchRequest(BaseModel):
    business_idea: str = Field(..., min_length=5, max_length=500)
    domain: str = Field(..., min_length=2, max_length=100)
    city: str = Field(..., min_length=2, max_length=100)
    target_customer: str = Field(..., min_length=2, max_length=300)
    known_competitors: Optional[str] = Field(default=None, max_length=500)


# ---- Structured output of the Strategy Analyst (CrewAI output_pydantic) ----

class CompetitorRow(BaseModel):
    name: str = Field(description="Company or product name")
    price: str = Field(description="Price exactly as published, e.g. 'Rs 40,000 per project', or 'Not published'")
    channel: str = Field(description="How they sell: website, LinkedIn, Clutch, marketplace, direct sales, etc.")
    strength: str = Field(description="Main strength in a few words")
    weakness: str = Field(description="Main weakness or customer complaint in a few words")
    source_url: str = Field(description="Full URL of the page the price / claim came from")


class StrategyOutput(BaseModel):
    competitors: list[CompetitorRow]
    market_gap: str = Field(description="The one opportunity nobody serves well today")
    positioning: str = Field(description="One-line offer with a price")


# ---- API responses ----

class AgentStep(BaseModel):
    seq: int
    agent: str
    message: str
    timestamp: datetime


class JobCreated(BaseModel):
    job_id: str
    status: JobState


class JobStatus(BaseModel):
    job_id: str
    status: JobState
    current_agent: Optional[str] = None
    total_steps: int
    steps: list[AgentStep]
    error: Optional[str] = None
    created_at: datetime
    finished_at: Optional[datetime] = None


class ReportResponse(BaseModel):
    job_id: str
    markdown: str
    competitors: list[CompetitorRow]
    market_gap: str
    positioning: str


class PdfRequest(BaseModel):
    markdown: str = Field(..., min_length=1)
    title: str = Field(default="LaunchScout Report", max_length=200)
