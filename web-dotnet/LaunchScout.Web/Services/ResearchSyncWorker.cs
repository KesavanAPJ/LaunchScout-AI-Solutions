using LaunchScout.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace LaunchScout.Web.Services;

/// <summary>
/// Background worker: every couple of seconds it asks the AI service about every
/// queued / running research job and copies new progress steps, the final report
/// and the competitor table into SQL Server. Pages only ever read the database.
/// </summary>
public class ResearchSyncWorker(IServiceScopeFactory scopeFactory, ILogger<ResearchSyncWorker> logger) : BackgroundService
{
    private static readonly TimeSpan Interval = TimeSpan.FromSeconds(2);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Interval);
        do
        {
            try
            {
                await SyncActiveJobsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Research sync pass failed");
            }
        } while (await timer.WaitForNextTickAsync(stoppingToken));
    }

    private async Task SyncActiveJobsAsync(CancellationToken ct)
    {
        using var scope = scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<LaunchScoutDbContext>();
        var ai = scope.ServiceProvider.GetRequiredService<AiServiceClient>();

        var active = await db.ResearchRequests
            .Where(r => r.JobId != null && (r.Status == ResearchStatus.Queued || r.Status == ResearchStatus.Running))
            .ToListAsync(ct);

        foreach (var request in active)
        {
            try
            {
                await SyncOneAsync(db, ai, request, ct);
            }
            catch (AiServiceException ex)
            {
                // AI service down or erroring: keep the job active and try again next tick.
                logger.LogWarning("Could not sync research {Id}: {Message}", request.Id, ex.Message);
            }
        }
    }

    private static async Task SyncOneAsync(LaunchScoutDbContext db, AiServiceClient ai, ResearchRequest request, CancellationToken ct)
    {
        var lastSeq = await db.AgentSteps
            .Where(s => s.ResearchRequestId == request.Id)
            .Select(s => (int?)s.Sequence)
            .MaxAsync(ct) ?? 0;

        var status = await ai.GetStatusAsync(request.JobId!, lastSeq, ct);
        if (status is null)
        {
            request.Status = ResearchStatus.Failed;
            request.CurrentAgent = null;
            request.Error = "The AI service no longer has this job (it was probably restarted). Please run the research again.";
            request.CompletedAt = DateTime.UtcNow;
            await db.SaveChangesAsync(ct);
            return;
        }

        foreach (var step in status.Steps.Where(s => s.Seq > lastSeq))
        {
            db.AgentSteps.Add(new AgentStep
            {
                ResearchRequestId = request.Id,
                Sequence = step.Seq,
                AgentName = Truncate(step.Agent, 100),
                Message = Truncate(step.Message, 1000),
                Timestamp = step.Timestamp.ToUniversalTime()
            });
        }

        request.CurrentAgent = status.CurrentAgent;
        switch (status.Status)
        {
            case "running":
                request.Status = ResearchStatus.Running;
                break;

            case "failed":
                request.Status = ResearchStatus.Failed;
                request.Error = Truncate(status.Error ?? "Unknown error", 2000);
                request.CompletedAt = status.FinishedAt?.ToUniversalTime() ?? DateTime.UtcNow;
                break;

            case "completed":
                var report = await ai.GetReportAsync(request.JobId!, ct);
                db.Reports.Add(new Report
                {
                    ResearchRequestId = request.Id,
                    Markdown = report.Markdown,
                    MarketGap = Truncate(report.MarketGap, 2000),
                    Positioning = Truncate(report.Positioning, 1000)
                });
                db.Competitors.AddRange(report.Competitors.Select(c => new Competitor
                {
                    ResearchRequestId = request.Id,
                    Name = Truncate(c.Name, 200),
                    Price = Truncate(c.Price, 200),
                    Channel = Truncate(c.Channel, 200),
                    Strength = Truncate(c.Strength, 500),
                    Weakness = Truncate(c.Weakness, 500),
                    SourceUrl = Truncate(c.SourceUrl, 1000)
                }));
                request.Status = ResearchStatus.Completed;
                request.CurrentAgent = null;
                request.CompletedAt = status.FinishedAt?.ToUniversalTime() ?? DateTime.UtcNow;
                break;
        }

        await db.SaveChangesAsync(ct);
    }

    private static string Truncate(string? value, int max) =>
        string.IsNullOrEmpty(value) ? string.Empty : value.Length <= max ? value : value[..(max - 3)] + "...";
}
