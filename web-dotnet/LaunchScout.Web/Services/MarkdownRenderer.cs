using Markdig;

namespace LaunchScout.Web.Services;

public static class MarkdownRenderer
{
    // Raw HTML in LLM output is disabled so a report can never inject scripts into the page.
    private static readonly MarkdownPipeline Pipeline = new MarkdownPipelineBuilder()
        .UseAdvancedExtensions()
        .DisableHtml()
        .Build();

    public static string ToHtml(string markdown) => Markdown.ToHtml(markdown ?? string.Empty, Pipeline);
}
