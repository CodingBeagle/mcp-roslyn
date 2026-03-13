namespace McpRoslynFeedback.Analysis;

/// <summary>
/// The complete result of analyzing a code submission.
/// </summary>
public sealed class CodeAnalysisResult
{
    public bool CompilationSucceeded { get; init; }
    public required IReadOnlyList<CodeFeedback> Feedback { get; init; }

    public int ErrorCount => Feedback.Count(f => f.Severity == CodeFeedbackSeverity.Error);
    public int WarningCount => Feedback.Count(f => f.Severity == CodeFeedbackSeverity.Warning);
    public int InfoCount => Feedback.Count(f => f.Severity == CodeFeedbackSeverity.Info);
}
