# Starts the ASP.NET Core Razor Pages app on http://localhost:5080
# The database (LaunchScoutDb on .\SQLEXPRESS) is created / migrated automatically on startup.
$ErrorActionPreference = "Stop"
$project = Join-Path $PSScriptRoot "web-dotnet\LaunchScout.Web\LaunchScout.Web.csproj"
dotnet run --project $project --launch-profile http
