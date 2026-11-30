using LaunchScout.Web.Data;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace LaunchScout.Web.Pages;

public record HistoryRow(
    int Id, string BusinessIdea, string Domain, string City, ResearchStatus Status,
    DateTime CreatedAt, DateTime? CompletedAt, int CompetitorCount);

public class HistoryModel(LaunchScoutDbContext db) : PageModel
{
    public List<HistoryRow> Rows { get; private set; } = [];

    public async Task OnGetAsync(CancellationToken ct)
    {
        Rows = await db.ResearchRequests.AsNoTracking()
            .OrderByDescending(r => r.CreatedAt)
            .Select(r => new HistoryRow(r.Id, r.BusinessIdea, r.Domain, r.City, r.Status,
                r.CreatedAt, r.CompletedAt, r.Competitors.Count))
            .ToListAsync(ct);
    }

    public async Task<IActionResult> OnPostDeleteAsync(int id, CancellationToken ct)
    {
        var research = await db.ResearchRequests.FindAsync([id], ct);
        if (research is not null)
        {
            db.ResearchRequests.Remove(research);
            await db.SaveChangesAsync(ct);
        }
        return RedirectToPage();
    }

    public static string Local(DateTime utc) =>
        DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToLocalTime().ToString("dd MMM yyyy, HH:mm");

    public static string BadgeClass(ResearchStatus s) => s switch
    {
        ResearchStatus.Completed => "bg-success",
        ResearchStatus.Failed => "bg-danger",
        ResearchStatus.Running => "bg-primary",
        _ => "bg-secondary"
    };
}
