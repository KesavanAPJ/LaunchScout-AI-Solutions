# Starts the Python FastAPI + CrewAI service on http://localhost:8000
$ErrorActionPreference = "Stop"
$service = Join-Path $PSScriptRoot "ai-service"
$python = Join-Path $service ".venv\Scripts\python.exe"

if (-not (Test-Path $python)) {
    Write-Host "Creating virtual environment and installing packages (first run only)..."
    python -m venv (Join-Path $service ".venv")
    & $python -m pip install -r (Join-Path $service "requirements.txt")
}
if (-not (Test-Path (Join-Path $service ".env"))) {
    Write-Warning "ai-service\.env not found. Copy .env.example to .env and add your GEMINI_API_KEY."
}

& $python -m uvicorn app.main:app --app-dir $service --host 127.0.0.1 --port 8000
