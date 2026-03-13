using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Text;

namespace McpRoslynFeedback.Analysis;

/// <summary>
/// Service that analyzes C# code using Roslyn compilation diagnostics and
/// custom syntax/semantic checks.
/// </summary>
public sealed class RoslynAnalysisService
{
    private static readonly CSharpParseOptions ParseOptions = CSharpParseOptions.Default
        .WithLanguageVersion(LanguageVersion.CSharp12);

    private readonly Lazy<IReadOnlyList<MetadataReference>> _references = new(LoadReferences);

    /// <summary>
    /// Analyzes the provided C# source files and returns structured feedback.
    /// </summary>
    /// <param name="sourceFiles">Dictionary of filename to source code content.</param>
    public CodeAnalysisResult Analyze(IReadOnlyDictionary<string, string> sourceFiles)
    {
        var syntaxTrees = new List<SyntaxTree>();
        foreach (var (fileName, source) in sourceFiles)
        {
            var tree = CSharpSyntaxTree.ParseText(
                SourceText.From(source),
                ParseOptions,
                path: fileName);
            syntaxTrees.Add(tree);
        }

        var compilation = CSharpCompilation.Create(
            "CodeReview",
            syntaxTrees,
            _references.Value,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary)
                .WithNullableContextOptions(NullableContextOptions.Enable));

        var feedback = new List<CodeFeedback>();

        // 1. Collect compiler diagnostics (errors and warnings)
        var compilerDiags = compilation.GetDiagnostics()
            .Where(d => d.Severity >= DiagnosticSeverity.Warning);

        foreach (var diag in compilerDiags)
        {
            feedback.Add(MapDiagnostic(diag));
        }

        // 2. Run custom syntax-based checks on each tree
        foreach (var tree in syntaxTrees)
        {
            var semanticModel = compilation.GetSemanticModel(tree);
            var customChecks = CustomChecks.Run(tree, semanticModel);
            feedback.AddRange(customChecks);
        }

        bool compilationSucceeded = !compilation.GetDiagnostics()
            .Any(d => d.Severity == DiagnosticSeverity.Error);

        return new CodeAnalysisResult
        {
            CompilationSucceeded = compilationSucceeded,
            Feedback = feedback
                .OrderBy(f => f.FilePath)
                .ThenBy(f => f.LineStart)
                .ToList()
        };
    }

    private static CodeFeedback MapDiagnostic(Diagnostic diagnostic)
    {
        var lineSpan = diagnostic.Location.GetMappedLineSpan();
        string filePath = lineSpan.Path ?? "unknown";
        int lineStart = lineSpan.StartLinePosition.Line + 1;
        int lineEnd = lineSpan.EndLinePosition.Line + 1;

        string? snippet = null;
        if (diagnostic.Location.SourceTree is { } sourceTree)
        {
            var text = sourceTree.GetText();
            var span = diagnostic.Location.SourceSpan;
            var startLine = text.Lines.GetLineFromPosition(span.Start);
            snippet = startLine.ToString().Trim();
        }

        return new CodeFeedback
        {
            RuleId = diagnostic.Id,
            Category = "Compiler",
            Severity = diagnostic.Severity switch
            {
                DiagnosticSeverity.Error => CodeFeedbackSeverity.Error,
                DiagnosticSeverity.Warning => CodeFeedbackSeverity.Warning,
                _ => CodeFeedbackSeverity.Info
            },
            Message = diagnostic.GetMessage(),
            FilePath = filePath,
            LineStart = lineStart,
            LineEnd = lineEnd,
            CodeSnippet = snippet
        };
    }

    private static IReadOnlyList<MetadataReference> LoadReferences()
    {
        var references = new List<MetadataReference>();

        // Load core BCL references from the runtime directory
        var runtimeDir = System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory();

        var essentialAssemblies = new[]
        {
            "System.Runtime.dll",
            "System.Collections.dll",
            "System.Linq.dll",
            "System.Console.dll",
            "System.Threading.dll",
            "System.Threading.Tasks.dll",
            "System.Text.RegularExpressions.dll",
            "System.IO.dll",
            "System.Net.Http.dll",
            "System.ComponentModel.dll",
            "System.ObjectModel.dll",
            "netstandard.dll",
            "mscorlib.dll",
            "System.Private.CoreLib.dll",
            "System.Runtime.Extensions.dll",
            "System.Collections.Concurrent.dll",
            "System.Collections.Immutable.dll",
            "System.Text.Json.dll",
            "System.Memory.dll",
        };

        foreach (var asm in essentialAssemblies)
        {
            var path = Path.Combine(runtimeDir, asm);
            if (File.Exists(path))
            {
                references.Add(MetadataReference.CreateFromFile(path));
            }
        }

        return references;
    }
}
