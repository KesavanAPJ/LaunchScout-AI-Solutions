"""Settings loaded from the .env file (never hard-code keys)."""
import os
from pathlib import Path

from dotenv import load_dotenv

SERVICE_DIR = Path(__file__).resolve().parent.parent
load_dotenv(SERVICE_DIR / ".env")

GEMINI_API_KEY = os.getenv("GEMINI_API_KEY", "").strip().strip('"')

# Model name: MODEL (full "provider/model") wins, else GEMINI_MODEL (bare Gemini model name).
_raw_model = (os.getenv("MODEL") or os.getenv("GEMINI_MODEL") or "gemini-2.5-flash").strip().strip('"')
MODEL = _raw_model if "/" in _raw_model else f"gemini/{_raw_model}"

SERPER_API_KEY = os.getenv("SERPER_API_KEY", "").strip().strip('"')
SEARCH_PROVIDER = "serper" if SERPER_API_KEY else "duckduckgo"

OUTPUT_DIR = SERVICE_DIR / os.getenv("OUTPUT_DIR", "output")

# Keep within Gemini rate limits (requests per minute across the whole crew).
MAX_RPM = int(os.getenv("MAX_RPM", "10"))
# How many research jobs may run at the same time.
MAX_CONCURRENT_JOBS = int(os.getenv("MAX_CONCURRENT_JOBS", "2"))
