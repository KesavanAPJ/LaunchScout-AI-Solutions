using System.Text;
using System.Text.RegularExpressions;
using LaunchScout.Web.Data;
using LaunchScout.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;
using Microsoft.EntityFrameworkCore;

namespace LaunchScout.Web.Pages.Research;

public partial class ReportModel(LaunchScoutDbContext db, AiServiceClient ai) : PageModel
{
    public ResearchRequest Research { get; private set; } = null!;
    public string ReportHtml { get; private set; } = string.Empty;
    public List<AgentStep> Steps { get; private set; } = [];

    [TempData] public string? Error { get; set; }

    public async Task<IActionResult> OnGetAsync(int id, CancellationToken ct)
    {
        var research = await LoadAsync(id, ct);
        if (research is null) return NotFound();
        if (research.Report is null) return RedirectToPage("/Research/Progress", new { id });

        Research = research;
        ReportHtml = MarkdownRenderer.ToHtml(research.Report.Markdown);
        Steps = await db.AgentSteps.AsNoTracking()
            .Where(s => s.ResearchRequestId == id)
            .OrderBy(s => s.Sequence)
            .ToListAsync(ct);
        return Page();
    }

    public async Task<IActionResult> OnGetMarkdownAsync(int id, CancellationToken ct)
    {
        var research = await LoadAsync(id, ct);
        if (research?.Report is null) return NotFound();
        return File(Encoding.UTF8.GetBytes(research.Report.Markdown), "text/markdown; charset=utf-8", FileName(research, "md"));
    }

    public async Task<IActionResult> OnGetPdfAsync(int id, CancellationToken ct)
    {
        var research = await LoadAsync(id, ct);
        if (research?.Report is null) return NotFound();
        try
        {
            var pdf = await ai.RenderPdfAsync(research.Report.Markdown, $"Competitor Report: {research.BusinessIdea}", ct);
            return File(pdf, "application/pdf", FileName(research, "pdf"));
        }
        catch (AiServiceException ex)
        {
            Error = "PDF download needs the AI service: " + ex.Message;
            return RedirectToPage(new { id });
        }
    }

    /// <summary>Only http(s) links are rendered as clickable, never javascript: or data: URLs.</summary>
    public static bool IsSafeUrl(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps);

    private Task<ResearchRequest?> LoadAsync(int id, CancellationToken ct) =>
        db.ResearchRequests.AsNoTracking()
            .Include(r => r.Report)
            .Include(r => r.Competitors)
            .FirstOrDefaultAsync(r => r.Id == id, ct);

    private static string FileName(ResearchRequest r, string ext)
    {
        var slug = SlugChars().Replace($"{r.BusinessIdea}-{r.City}".ToLowerInvariant(), "-").Trim('-');
        if (slug.Length > 50) slug = slug[..50].Trim('-');
        return $"launchscout-{r.Id}-{slug}.{ext}";
    }

    [GeneratedRegex("[^a-z0-9]+")]
    private static partial Regex SlugChars();
}
