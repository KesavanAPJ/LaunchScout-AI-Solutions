using System.ComponentModel.DataAnnotations;
using LaunchScout.Web.Data;
using LaunchScout.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace LaunchScout.Web.Pages;

public class ResearchInput
{
    [Required, StringLength(500, MinimumLength = 5)]
    [Display(Name = "Business idea")]
    public string BusinessIdea { get; set; } =
        "Providing AI software solutions (chatbots, document automation, predictive analytics) for various domains";

    [Required]
    [Display(Name = "Domain")]
    public string Domain { get; set; } = "Multi-domain";

    [Required, StringLength(100, MinimumLength = 2)]
    [Display(Name = "City / market")]
    public string City { get; set; } = "Coimbatore";

    [Required, StringLength(300, MinimumLength = 2)]
    [Display(Name = "Target customer")]
    public string TargetCustomer { get; set; } = "SMEs with 20 to 500 employees";

    [StringLength(500)]
    [Display(Name = "Known competitors (optional)")]
    public string? KnownCompetitors { get; set; }
}

public class IndexModel(LaunchScoutDbContext db, AiServiceClient ai) : PageModel
{
    public static readonly string[] Domains =
    [
        "Multi-domain", "Healthcare", "Retail & E-commerce", "Education", "Manufacturing",
        "Finance & Banking", "Real Estate", "Logistics", "Hospitality", "Agriculture"
    ];

    [BindProperty]
    public ResearchInput Input { get; set; } = new();

    public HealthDto? Health { get; private set; }

    public async Task OnGetAsync(CancellationToken ct)
    {
        Health = await ai.GetHealthAsync(ct);
    }

    public async Task<IActionResult> OnPostAsync(CancellationToken ct)
    {
        if (!Domains.Contains(Input.Domain))
            ModelState.AddModelError("Input.Domain", "Please pick a domain from the list.");

        if (!ModelState.IsValid)
        {
            Health = await ai.GetHealthAsync(ct);
            return Page();
        }

        var known = string.IsNullOrWhiteSpace(Input.KnownCompetitors) ? null : Input.KnownCompetitors.Trim();
        string jobId;
        try
        {
            jobId = await ai.StartResearchAsync(
                new StartResearchDto(Input.BusinessIdea.Trim(), Input.Domain, Input.City.Trim(), Input.TargetCustomer.Trim(), known), ct);
        }
        catch (AiServiceException ex)
        {
            ModelState.AddModelError(string.Empty, ex.Message);
            Health = await ai.GetHealthAsync(ct);
            return Page();
        }

        var research = new ResearchRequest
        {
            BusinessIdea = Input.BusinessIdea.Trim(),
            Domain = Input.Domain,
            City = Input.City.Trim(),
            TargetCustomer = Input.TargetCustomer.Trim(),
            KnownCompetitors = known,
            JobId = jobId,
            Status = ResearchStatus.Queued
        };
        db.ResearchRequests.Add(research);
        await db.SaveChangesAsync(ct);

        return RedirectToPage("/Research/Progress", new { id = research.Id });
    }
}
