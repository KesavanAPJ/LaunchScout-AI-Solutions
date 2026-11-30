using System.ComponentModel.DataAnnotations;

namespace LaunchScout.Web.Data;

public enum ResearchStatus
{
    Queued,
    Running,
    Completed,
    Failed
}

/// <summary>One research run submitted from the form.</summary>
public class ResearchRequest
{
    public int Id { get; set; }

    [MaxLength(500)] public required string BusinessIdea { get; set; }
    [MaxLength(100)] public required string Domain { get; set; }
    [MaxLength(100)] public required string City { get; set; }
    [MaxLength(300)] public required string TargetCustomer { get; set; }
    [MaxLength(500)] public string? KnownCompetitors { get; set; }

    /// <summary>Job id returned by the Python AI service.</summary>
    [MaxLength(64)] public string? JobId { get; set; }

    public ResearchStatus Status { get; set; } = ResearchStatus.Queued;
    [MaxLength(100)] public string? CurrentAgent { get; set; }
    [MaxLength(2000)] public string? Error { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? CompletedAt { get; set; }

    public List<AgentStep> AgentSteps { get; set; } = [];
    public Report? Report { get; set; }
    public List<Competitor> Competitors { get; set; } = [];
}

/// <summary>One line of the live agent progress log.</summary>
public class AgentStep
{
    public long Id { get; set; }
    public int ResearchRequestId { get; set; }
    public int Sequence { get; set; }
    [MaxLength(100)] public required string AgentName { get; set; }
    [MaxLength(1000)] public required string Message { get; set; }
    public DateTime Timestamp { get; set; }
}

/// <summary>The final Markdown report plus the strategist's headline findings.</summary>
public class Report
{
    public int Id { get; set; }
    public int ResearchRequestId { get; set; }
    public required string Markdown { get; set; }
    [MaxLength(2000)] public string? MarketGap { get; set; }
    [MaxLength(1000)] public string? Positioning { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>Structured competitor row (from the Strategy Analyst's JSON output).</summary>
public class Competitor
{
    public int Id { get; set; }
    public int ResearchRequestId { get; set; }
    [MaxLength(200)] public required string Name { get; set; }
    [MaxLength(200)] public string? Price { get; set; }
    [MaxLength(200)] public string? Channel { get; set; }
    [MaxLength(500)] public string? Strength { get; set; }
    [MaxLength(500)] public string? Weakness { get; set; }
    [MaxLength(1000)] public string? SourceUrl { get; set; }
}
