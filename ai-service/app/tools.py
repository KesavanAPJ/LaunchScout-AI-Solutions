"""Tools the agents use to reach the real web."""
from typing import Type

import requests
from bs4 import BeautifulSoup
from crewai.tools import BaseTool
from crewai_tools import SerperDevTool
from ddgs import DDGS
from pydantic import BaseModel, Field

from app import config

MAX_PAGE_CHARS = 6000


class _SearchInput(BaseModel):
    query: str = Field(..., description="What to search for on the web")


class DuckDuckGoSearchTool(BaseTool):
    name: str = "web_search"
    description: str = (
        "Search the web. Returns up to 8 results, each with a title, URL and snippet. "
        "Use specific queries, e.g. 'AI chatbot development company Coimbatore pricing'."
    )
    args_schema: Type[BaseModel] = _SearchInput

    def _run(self, query: str) -> str:
        try:
            results = DDGS().text(query, region="in-en", max_results=8)
        except Exception as exc:  # network errors, rate limits
            return f"Search failed for '{query}': {exc}. Try a different query."
        if not results:
            return f"No results for '{query}'. Try a broader query."
        return "\n\n".join(
            f"[{i}] {r.get('title', '')}\nURL: {r.get('href', '')}\n{r.get('body', '')}"
            for i, r in enumerate(results, 1)
        )


class _ScrapeInput(BaseModel):
    url: str = Field(..., description="Full URL of the page to read, starting with http:// or https://")


class ScrapePageTool(BaseTool):
    name: str = "read_web_page"
    description: str = (
        "Read the visible text of a web page (pricing pages, service pages, review pages). "
        f"Returns at most {MAX_PAGE_CHARS} characters."
    )
    args_schema: Type[BaseModel] = _ScrapeInput

    def _run(self, url: str) -> str:
        if not url.startswith(("http://", "https://")):
            return "Invalid URL: it must start with http:// or https://"
        try:
            resp = requests.get(
                url,
                timeout=15,
                headers={"User-Agent": "Mozilla/5.0 (compatible; LaunchScoutResearch/1.0)"},
            )
            resp.raise_for_status()
        except requests.RequestException as exc:
            return f"Could not read {url}: {exc}"
        soup = BeautifulSoup(resp.text, "html.parser")
        for tag in soup(["script", "style", "noscript", "svg", "header", "footer", "nav"]):
            tag.decompose()
        text = " ".join(soup.get_text(" ").split())
        if not text:
            return f"{url} has no readable text."
        return f"SOURCE: {url}\n{text[:MAX_PAGE_CHARS]}"


def make_search_tool() -> BaseTool:
    """Serper when a key is configured, otherwise free DuckDuckGo search."""
    if config.SERPER_API_KEY:
        return SerperDevTool(n_results=8)
    return DuckDuckGoSearchTool()


def make_scrape_tool() -> BaseTool:
    return ScrapePageTool()
