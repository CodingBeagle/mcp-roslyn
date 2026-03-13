using System.ComponentModel;
using System.Text;
using System.Text.Json;
using McpRoslynFeedback.Analysis;
using ModelContextProtocol.Server;

namespace McpRoslynFeedback.Tools;

[McpServerToolType]
public static class AnalyzeCodeTool
{
    [McpServerTool, Description(
        "Analyzes C# source code using Roslyn and returns structured feedback on compilation errors, " +
        "code quality, design, performance, and maintainability issues. " +
        "Submit your refactored C# code draft to get actionable feedback before finalizing changes. " +
        "Each source file should be provided as a JSON object mapping filename to source code content.")]
    public static string AnalyzeCSharp(
        RoslynAnalysisService analysisService,
        [Description(
            "A JSON object mapping file names to C# source code content. " +
            "Example: {\"MyClass.cs\": \"using System;\\nnamespace Foo { ... }\", \"Helper.cs\": \"...\"} " +
            "You can submit one or many files. Each file will be compiled together and analyzed.")]
        string sourceFilesJson)
    {
        Dictionary<string, string>? sourceFiles;
        try
        {
            sourceFiles = JsonSerializer.Deserialize<Dictionary<string, string>>(sourceFilesJson);
        }
        catch (JsonException ex)
        {
            return FormatError($"Invalid JSON for sourceFilesJson: {ex.Message}. Expected a JSON object mapping filenames to source code strings.");
        }

        if (sourceFiles is null || sourceFiles.Count == 0)
        {
            return FormatError("No source files provided. Provide at least one file as a JSON object: {\"FileName.cs\": \"source code\"}");
        }

        var result = analysisService.Analyze(sourceFiles);
        return FormatResult(result);
    }

    private static string FormatResult(CodeAnalysisResult result)
    {
        var sb = new StringBuilder();

        sb.AppendLine("# C# Code Analysis Report");
        sb.AppendLine();

        // Summary
        sb.AppendLine("## Summary");
        sb.AppendLine($"- Compilation: {(result.CompilationSucceeded ? "SUCCEEDED" : "FAILED")}");
        sb.AppendLine($"- Errors: {result.ErrorCount}");
        sb.AppendLine($"- Warnings: {result.WarningCount}");
        sb.AppendLine($"- Info: {result.InfoCount}");
        sb.AppendLine();

        if (result.Feedback.Count == 0)
        {
            sb.AppendLine("No issues found. The code looks good!");
            return sb.ToString();
        }

        // Group by severity for clear prioritization
        var errors = result.Feedback.Where(f => f.Severity == CodeFeedbackSeverity.Error).ToList();
        var warnings = result.Feedback.Where(f => f.Severity == CodeFeedbackSeverity.Warning).ToList();
        var infos = result.Feedback.Where(f => f.Severity == CodeFeedbackSeverity.Info).ToList();

        if (errors.Count > 0)
        {
            sb.AppendLine("## ERRORS (must fix)");
            FormatFeedbackGroup(sb, errors);
        }

        if (warnings.Count > 0)
        {
            sb.AppendLine("## WARNINGS (should fix)");
            FormatFeedbackGroup(sb, warnings);
        }

        if (infos.Count > 0)
        {
            sb.AppendLine("## INFO (consider fixing)");
            FormatFeedbackGroup(sb, infos);
        }

        // Rule reference table
        sb.AppendLine("## Rule Reference");
        sb.AppendLine("| Rule | Category | Description |");
        sb.AppendLine("|------|----------|-------------|");

        var uniqueRules = result.Feedback
            .Select(f => (f.RuleId, f.Category))
            .Distinct()
            .OrderBy(r => r.RuleId);

        foreach (var (ruleId, category) in uniqueRules)
        {
            sb.AppendLine($"| {ruleId} | {category} | {GetRuleDescription(ruleId)} |");
        }

        return sb.ToString();
    }

    private static void FormatFeedbackGroup(StringBuilder sb, List<CodeFeedback> items)
    {
        foreach (var item in items)
        {
            sb.AppendLine($"- **[{item.RuleId}]** `{item.FilePath}:{item.LineStart}` — {item.Message}");
            if (item.CodeSnippet is not null)
            {
                sb.AppendLine($"  ```csharp");
                sb.AppendLine($"  {item.CodeSnippet}");
                sb.AppendLine($"  ```");
            }
        }
        sb.AppendLine();
    }

    private static string FormatError(string message)
    {
        return $"# Analysis Error\n\n{message}";
    }

    private static string GetRuleDescription(string ruleId) => ruleId switch
    {
        "MCPR001" => "Method too long",
        "MCPR002" => "Too many parameters",
        "MCPR003" => "Class too long",
        "MCPR004" => "Deep nesting",
        "MCPR005" => "Empty catch block",
        "MCPR006" => "Public mutable field",
        "MCPR007" => "Magic number",
        "MCPR008" => "God class (too many methods)",
        "MCPR009" => "Too many properties",
        "MCPR010" => "Mutable static field",
        "MCPR011" => "String concatenation in loop",
        "MCPR012" => "Disposable not in using statement",
        "MCPR013" => "Async void method",
        "MCPR014" => "Unused parameter",
        _ => ruleId.StartsWith("CS") ? "Compiler diagnostic" : "Custom check"
    };
}
