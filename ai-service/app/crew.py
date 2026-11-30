"""The LaunchScout crew: four role-based agents that run in sequence.

Market Researcher -> Review Analyst -> Strategy Analyst -> Report Writer
Each task receives the earlier tasks' output as context.
"""
from pathlib import Path
from typing import Any, Callable

from crewai import LLM, Agent, Crew, Process, Task

from app import config
from app.schemas import ResearchRequest, StrategyOutput
from app.tools import make_scrape_tool, make_search_tool

AGENT_NAMES = ["Market Researcher", "Review Analyst", "Strategy Analyst", "Report Writer"]

StepHandler = Callable[[str, Any], None]
TaskHandler = Callable[[Any], None]


def _brief(req: ResearchRequest) -> str:
    known = req.known_competitors.strip() if req.known_competitors else "none given"
    return (
        f"Business idea   : {req.business_idea}\n"
        f"Domain / sector : {req.domain}\n"
        f"City / market   : {req.city}\n"
        f"Target customer : {req.target_customer}\n"
        f"Known competitors: {known}"
    )


def build_crew(
    req: ResearchRequest,
    on_step: StepHandler,
    on_task_done: TaskHandler,
    report_path: Path,
) -> tuple[Crew, list[Task]]:
    llm = LLM(model=config.MODEL, api_key=config.GEMINI_API_KEY, temperature=0.3)
    search = make_search_tool()
    scrape = make_scrape_tool()
    brief = _brief(req)

    def step_cb(agent_name: str):
        return lambda step: on_step(agent_name, step)

    # ------------------------------------------------------------------ agents
    researcher = Agent(
        role="Market Researcher",
        goal=(
            f"Find 3 to 5 real competitors for '{req.business_idea}' serving the {req.domain} "
            f"domain in or around {req.city}, with their prices, offers and sales channels, "
            "each backed by a source URL."
        ),
        backstory=(
            "You are a market research analyst at a startup consultancy in India. You have "
            "researched hundreds of IT services and SaaS markets. You only report facts you "
            "found on a real web page, and you always note the URL."
        ),
        tools=[search, scrape],
        llm=llm,
        max_iter=12,
        allow_delegation=False,
        step_callback=step_cb("Market Researcher"),
    )

    review_analyst = Agent(
        role="Review Analyst",
        goal=(
            "For each competitor, find what customers praise and what they complain about, "
            "using public reviews (Clutch, GoodFirms, G2, Google reviews, LinkedIn, forums)."
        ),
        backstory=(
            "You spent years in customer success for B2B software companies. You read reviews "
            "carefully, group them into themes, and quote the source of every theme."
        ),
        tools=[search, scrape],
        llm=llm,
        max_iter=12,
        allow_delegation=False,
        step_callback=step_cb("Review Analyst"),
    )

    strategist = Agent(
        role="Strategy Analyst",
        goal=(
            "Build a competitor comparison matrix, identify the clearest market gap and "
            "recommend positioning and a price for the new business."
        ),
        backstory=(
            "You are a strategy consultant who helps founders find a sharp, defensible niche. "
            "You reason only from the evidence the researchers gave you and never invent numbers."
        ),
        tools=[],
        llm=llm,
        max_iter=6,
        allow_delegation=False,
        step_callback=step_cb("Strategy Analyst"),
    )

    writer = Agent(
        role="Report Writer",
        goal="Write a clean, founder-friendly competitor report in Markdown with numbered sources.",
        backstory=(
            "You write crisp business reports for busy founders. Every price or claim in your "
            "report points to a numbered source, and you keep the language simple."
        ),
        tools=[],
        llm=llm,
        max_iter=6,
        allow_delegation=False,
        step_callback=step_cb("Report Writer"),
    )

    # ------------------------------------------------------------------- tasks
    research_task = Task(
        description=(
            f"Research the market for this new business:\n{brief}\n\n"
            "1. Search the web for companies already selling this kind of offering to this "
            "domain in or near the city (local agencies, Indian SaaS vendors, and well-known "
            "players that sell there). Include any known competitors listed above.\n"
            "2. Open their websites / pricing pages to collect what they offer and charge.\n"
            "3. Keep 3 to 5 of the most relevant, real competitors.\n"
            "Never invent a price. If a price is not published, write 'Not published' and give "
            "the typical price range you found on a cited page if any."
        ),
        expected_output=(
            "A Markdown list with one block per competitor (3 to 5 blocks). Each block has: "
            "Name, Website, What they offer (1-2 lines), Price (as published or 'Not published'), "
            "Sales channel, and Source URLs (full https links)."
        ),
        agent=researcher,
    )

    review_task = Task(
        description=(
            f"Business context:\n{brief}\n\n"
            "For every competitor found by the Market Researcher, search for public customer "
            "reviews and feedback. Summarise the top 2 praises and top 2 complaints for each, "
            "then list the complaints that appear across several competitors."
        ),
        expected_output=(
            "Markdown with one section per competitor: 'Praised for' (2 bullets) and "
            "'Complaints' (2 bullets), each bullet ending with its source URL. Then a section "
            "'Common complaints' with 3 to 5 bullets naming which competitors they apply to."
        ),
        agent=review_analyst,
        context=[research_task],
    )

    strategy_task = Task(
        description=(
            f"Business context:\n{brief}\n\n"
            "Using only the research and review findings, build a comparison of the competitors "
            "(name, price, channel, main strength, main weakness, source URL), identify the one "
            "biggest market gap, and recommend a one-line positioning with a price in Indian Rupees."
        ),
        expected_output=(
            "JSON matching the schema: competitors (3 to 5 rows with name, price, channel, "
            "strength, weakness, source_url), market_gap (2-3 sentences), positioning "
            "(one line including a price)."
        ),
        agent=strategist,
        context=[research_task, review_task],
        output_pydantic=StrategyOutput,
    )

    report_task = Task(
        description=(
            f"Write the final competitor report for:\n{brief}\n\n"
            "Use the research, reviews and strategy from your colleagues. Use these exact "
            "headings, in this order:\n"
            f"# Competitor Report: {req.business_idea}, {req.city}\n"
            "## 1. Key Competitors  (a Markdown table: Competitor | Price | Channel | Strength | "
            "Weakness, with a [n] source number in each row)\n"
            "## 2. What Customers Complain About  (bullets, naming the competitors)\n"
            "## 3. Market Gap\n"
            "## 4. Recommended Positioning  (one quoted line with a price)\n"
            "## 5. 30-Day Launch Plan  (Week 1 to Week 4, 1-2 practical actions each)\n"
            "## 6. Sources  (numbered list [1], [2], ... of full URLs)\n"
            "Write prices in Rs. Do not wrap the report in code fences."
        ),
        expected_output=(
            "A complete Markdown report with exactly the 6 numbered sections above, a "
            "competitor table with at least 3 rows, and a numbered Sources list of full URLs."
        ),
        agent=writer,
        context=[research_task, review_task, strategy_task],
        output_file=str(report_path),
    )

    tasks = [research_task, review_task, strategy_task, report_task]
    crew = Crew(
        agents=[researcher, review_analyst, strategist, writer],
        tasks=tasks,
        process=Process.sequential,
        task_callback=on_task_done,
        max_rpm=config.MAX_RPM,
        verbose=False,
    )
    return crew, tasks
