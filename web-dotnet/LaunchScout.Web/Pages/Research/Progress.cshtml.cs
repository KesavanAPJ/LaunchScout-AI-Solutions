using LaunchScout.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace LaunchScout.Web.Pages.Research;

public class ProgressModel(LaunchScoutDbContext db) : PageModel
{
    public static readonly string[] Agents = ["Market Researcher", "Review Analyst", "Strategy Analyst", "Report Writer"];

    public ResearchRequest Research { get; private set; } = null!;
    public List<AgentStep> Steps { get; private set; } = [];

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken ct)
    {
        var research = await db.ResearchRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);
        if (research is null) return NotFound();
        if (research.Status == ResearchStatus.Completed) return RedirectToPage("/Research/Report", new { id });

        Research = research;
        Steps = await db.AgentSteps.AsNoTracking()
            .Where(s => s.ResearchRequestId == id)
            .OrderBy(s => s.Sequence)
            .ToListAsync(ct);
        return Page();
    }

    /// <summary>Polled by the page every 2 seconds: GET ?handler=Status&amp;after=N</summary>
    public async Task<IActionResult> OnGetStatusAsync(int id, int after, CancellationToken ct)
    {
        var research = await db.ResearchRequests.AsNoTracking().FirstOrDefaultAsync(r => r.Id == id, ct);
        if (research is null) return NotFound();

        var steps = await db.AgentSteps.AsNoTracking()
            .Where(s => s.ResearchRequestId == id && s.Sequence > after)
            .OrderBy(s => s.Sequence)
            .ToListAsync(ct);

        return new JsonResult(new
        {
            status = research.Status.ToString(),
            currentAgent = research.CurrentAgent,
            error = research.Error,
            steps = steps.Select(s => new
            {
                seq = s.Sequence,
                agent = s.AgentName,
                message = s.Message,
                time = DateTime.SpecifyKind(s.Timestamp, DateTimeKind.Utc).ToLocalTime().ToString("HH:mm:ss")
            })
        });
    }
}
