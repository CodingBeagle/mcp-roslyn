namespace McpRoslynFeedback.Analysis;

/// <summary>
/// Represents a single piece of feedback about submitted code.
/// </summary>
public sealed class CodeFeedback
{
    public required string RuleId { get; init; }
    public required string Category { get; init; }
    public required CodeFeedbackSeverity Severity { get; init; }
    public required string Message { get; init; }
    public required string FilePath { get; init; }
    public required int LineStart { get; init; }
    public required int LineEnd { get; init; }
    public string? CodeSnippet { get; init; }
}

public enum CodeFeedbackSeverity
{
    Info,
    Warning,
    Error
}
