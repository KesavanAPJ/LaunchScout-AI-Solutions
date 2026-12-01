# LaunchScout AI: Competitor Research Crew (.NET + Python)

Social Eagle AI Academy, **Use Case 02 (AI Agents, CrewAI)** with two changes:

1. **Business idea**: *providing AI software solutions for various domains* (instead of millet meal boxes).
2. **Architecture**: an **ASP.NET Core Razor Pages** app (.NET 10) talks to a **Python FastAPI** AI service that runs the CrewAI crew. Results are stored in **SQL Server Express** via EF Core.

Four agents research the market for a business idea and deliver a competitor report with prices, customer complaints, the market gap, positioning, a 30-day launch plan and sources.

## Architecture

```
Browser ──► ASP.NET Core Razor Pages (.NET 10) ──HttpClient──► FastAPI (Python) ──► CrewAI crew (Gemini)
              │  form · live progress · report · history          job runner           Market Researcher
              │                                                                         Review Analyst
              ├─ ResearchSyncWorker (BackgroundService, every 2s)                       Strategy Analyst
              │     copies progress + report from FastAPI into the DB                   Report Writer
              └─ EF Core ──► SQL Server Express (LaunchScoutDb)                         tools: web search, page reader
```

* FastAPI only runs the crew and keeps jobs in memory.
* The .NET app owns the database. A background worker polls running jobs and saves every agent step, the final report and a structured competitor table.
* Pages read only from SQL Server, so reports stay available after the AI service restarts.

## The crew (CrewAI, sequential process)

| Agent | Goal | Tools |
|---|---|---|
| Market Researcher | Find 3 to 5 real competitors with prices, offers and channels | Web search, page reader |
| Review Analyst | Find what customers praise and complain about | Web search, page reader |
| Strategy Analyst | Comparison matrix, market gap, positioning (structured JSON via `output_pydantic`) | None |
| Report Writer | 6-section Markdown report with numbered sources (`output_file`) | None |

Web search uses **DuckDuckGo** (no key needed). If `SERPER_API_KEY` is set in `.env`, Serper is used instead.

## Prerequisites

* .NET SDK 10
* Python 3.11+
* SQL Server Express running as `.\SQLEXPRESS` (Windows authentication)
* A Google Gemini API key ([get one here](https://aistudio.google.com/apikey))

## How to run

Run the two parts in **two separate terminals**. Start the AI service first, then the .NET web app.

| Part | Folder | URL once running |
|---|---|---|
| AI service (Python FastAPI + CrewAI) | [`ai-service/`](ai-service) | http://localhost:8000 · API docs: http://localhost:8000/docs · health: http://localhost:8000/health |
| Web app (ASP.NET Core Razor Pages) | [`web-dotnet/LaunchScout.Web/`](web-dotnet/LaunchScout.Web) | **http://localhost:5080** (open this in your browser) |

### Step 0: clone and configure (first time only)

```powershell
git clone https://github.com/KesavanAPJ/LaunchScout-AI-Solutions.git
cd LaunchScout-AI-Solutions
Copy-Item ai-service\.env.example ai-service\.env
```

Open `ai-service\.env` and set your key:

```ini
GEMINI_API_KEY=your-gemini-api-key
GEMINI_MODEL=gemini-2.5-flash
```

### Step 1: run the AI service (terminal 1)

**Option A, using the script** (creates `.venv` and installs packages on first run):

```powershell
.\start-ai-service.ps1
```

**Option B, manually:**

```powershell
cd ai-service
python -m venv .venv
.\.venv\Scripts\Activate.ps1
pip install -r requirements.txt          # first time only
uvicorn app.main:app --host 127.0.0.1 --port 8000
```

Check it at http://localhost:8000/health. You should see `"status": "ok"` and `"gemini_key_loaded": true`.

> If PowerShell blocks the script, run `Set-ExecutionPolicy -Scope CurrentUser RemoteSigned` once, or use `.\.venv\Scripts\python.exe -m uvicorn ...` without activating.

### Step 2: run the .NET web app (terminal 2)

**Option A, using the script:**

```powershell
.\start-web.ps1
```

**Option B, manually:**

```powershell
cd web-dotnet\LaunchScout.Web
dotnet run --launch-profile http
```

On startup the app creates or upgrades the `LaunchScoutDb` database on `.\SQLEXPRESS` automatically (EF Core migrations), so no manual database step is needed.

Open **http://localhost:5080**. The "AI service status" box on the home page should say **Online** with the Gemini key **loaded**.

### Step 3: use it

1. On http://localhost:5080, keep the sample input (or enter your own idea, domain and city) and click **Start research**.
2. Watch the agents work on the progress page (`/Research/Progress/{id}`). A run takes about 2 to 8 minutes.
3. Read the report (`/Research/Report/{id}`) and download it as `.md` or PDF.
4. See all past runs at http://localhost:5080/History.

### Configuration

| Setting | File | Default |
|---|---|---|
| Gemini key and model, Serper key, rate limit | `ai-service/.env` | `GEMINI_MODEL=gemini-2.5-flash`, `MAX_RPM=10` |
| SQL Server connection string | `web-dotnet/LaunchScout.Web/appsettings.json` → `ConnectionStrings:LaunchScoutDb` | `Server=.\SQLEXPRESS;Database=LaunchScoutDb;Trusted_Connection=True;TrustServerCertificate=True` |
| AI service URL used by the web app | `web-dotnet/LaunchScout.Web/appsettings.json` → `AiService:BaseUrl` | `http://localhost:8000` |
| Web app port | `web-dotnet/LaunchScout.Web/Properties/launchSettings.json` | `5080` |

### Troubleshooting

| Problem | Fix |
|---|---|
| Home page says "AI service is not reachable" | Start the AI service (Step 1) and check http://localhost:8000/health |
| "Gemini key: missing" | Set `GEMINI_API_KEY` in `ai-service/.env` and restart the AI service |
| Web app fails at startup with a SQL error | Make sure the `SQL Server (SQLEXPRESS)` Windows service is running, or change the connection string |
| A run shows "AI service no longer has this job" | The AI service was restarted during a run. Start the research again |
| Port 8000 or 5080 already in use | Stop the other process, or change the port (and `AiService:BaseUrl` if you move the AI service) |

## Pages

| URL | What it does |
|---|---|
| `/` | Input form: business idea, domain, city, target customer, known competitors. Shows AI service status. |
| `/Research/Progress/{id}` | Live view: which agent is working plus the agent log (polls every 2 seconds) |
| `/Research/Report/{id}` | Market gap, positioning, competitor matrix, full report, agent log; download `.md` or PDF |
| `/History` | All past runs from SQL Server; open or delete |

## AI service API (FastAPI)

| Method + path | What it does |
|---|---|
| `GET /health` | Model, Gemini key loaded, search provider |
| `POST /api/research` | Start a crew run, returns `202 {job_id}` |
| `GET /api/research/{job_id}?since=N` | Status, current agent, steps after `N` |
| `GET /api/research/{job_id}/report` | Markdown report + competitors + market gap + positioning (`409` until finished) |
| `POST /api/pdf` | Render Markdown to PDF |

## Database (SQL Server Express, EF Core migrations)

| Table | Key columns | Purpose |
|---|---|---|
| `ResearchRequests` | Id, BusinessIdea, Domain, City, TargetCustomer, KnownCompetitors, JobId, Status, CurrentAgent, Error, CreatedAt, CompletedAt | One row per research run |
| `AgentSteps` | Id, ResearchRequestId, Sequence (unique per run), AgentName, Message, Timestamp | Live progress log |
| `Reports` | Id, ResearchRequestId (unique), Markdown, MarketGap, Positioning, CreatedAt | Final report |
| `Competitors` | Id, ResearchRequestId, Name, Price, Channel, Strength, Weakness, SourceUrl | Structured competitor matrix |

## Sample input

```
Business idea   : Providing AI software solutions (chatbots, document automation, predictive analytics) for various domains
Domain          : Multi-domain
City            : Coimbatore
Target customer : SMEs with 20 to 500 employees
Known competitors: (blank)
```

## Sample output (format)

```markdown
# Competitor Report: Providing AI software solutions ..., Coimbatore
## 1. Key Competitors
| Competitor | Price | Channel | Strength | Weakness |
## 2. What Customers Complain About
## 3. Market Gap
## 4. Recommended Positioning
## 5. 30-Day Launch Plan
## 6. Sources
[1] https://...
```

## Project structure

```
ai-service/            FastAPI + CrewAI
  app/main.py          API endpoints
  app/crew.py          4 agents + 4 tasks
  app/jobs.py          background job runner + progress log
  app/tools.py         DuckDuckGo search, page reader (Serper optional)
  app/pdf.py           Markdown -> PDF
web-dotnet/LaunchScout.Web/
  Data/                EF Core entities, DbContext, migrations
  Services/            AiServiceClient (typed HttpClient), ResearchSyncWorker, MarkdownRenderer
  Pages/               Index, Research/Progress, Research/Report, History
```

## Security notes

* API keys live only in `ai-service/.env`, which is git-ignored.
* SQL Server uses Windows authentication, so there is no password in config.
* Raw HTML in LLM output is disabled when rendering Markdown, and only http(s) source links are clickable.
