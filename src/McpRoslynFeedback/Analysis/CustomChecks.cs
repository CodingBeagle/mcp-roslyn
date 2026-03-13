using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace McpRoslynFeedback.Analysis;

/// <summary>
/// Custom Roslyn-based code quality checks tailored for C# refactoring feedback.
/// These checks go beyond compiler diagnostics to flag style, design, and maintainability issues.
/// </summary>
public static class CustomChecks
{
    public static List<CodeFeedback> Run(SyntaxTree tree, SemanticModel semanticModel)
    {
        var feedback = new List<CodeFeedback>();
        var root = tree.GetRoot();
        var filePath = tree.FilePath;

        CheckMethodLength(root, filePath, feedback);
        CheckParameterCount(root, filePath, feedback);
        CheckClassLength(root, filePath, feedback);
        CheckNestedDepth(root, filePath, feedback);
        CheckEmptyCatchBlocks(root, filePath, feedback);
        CheckPublicFieldsOnClasses(root, filePath, feedback);
        CheckMagicNumbers(root, filePath, semanticModel, feedback);
        CheckGodClass(root, filePath, feedback);
        CheckMutableStaticFields(root, filePath, feedback);
        CheckStringConcatInLoop(root, filePath, semanticModel, feedback);
        CheckDisposableNotDisposed(root, filePath, semanticModel, feedback);
        CheckAsyncVoidMethods(root, filePath, feedback);
        CheckUnusedParameters(root, filePath, semanticModel, feedback);

        return feedback;
    }

    private static void CheckMethodLength(SyntaxNode root, string filePath, List<CodeFeedback> feedback)
    {
        const int maxLines = 30;

        foreach (var method in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
        {
            var body = method.Body ?? (SyntaxNode?)method.ExpressionBody;
            if (body is null) continue;

            var lineSpan = body.GetLocation().GetLineSpan();
            int lines = lineSpan.EndLinePosition.Line - lineSpan.StartLinePosition.Line + 1;
            if (lines > maxLines)
            {
                AddFeedback(feedback, "MCPR001", "Maintainability", CodeFeedbackSeverity.Warning,
                    $"Method '{method.Identifier.Text}' is {lines} lines long (max recommended: {maxLines}). Consider extracting smaller methods.",
                    filePath, method.Identifier.GetLocation());
            }
        }
    }

    private static void CheckParameterCount(SyntaxNode root, string filePath, List<CodeFeedback> feedback)
    {
        const int maxParams = 5;

        foreach (var method in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
        {
            int paramCount = method.ParameterList.Parameters.Count;
            if (paramCount > maxParams)
            {
                AddFeedback(feedback, "MCPR002", "Design", CodeFeedbackSeverity.Warning,
                    $"Method '{method.Identifier.Text}' has {paramCount} parameters (max recommended: {maxParams}). Consider using a parameter object or builder pattern.",
                    filePath, method.Identifier.GetLocation());
            }
        }

        foreach (var ctor in root.DescendantNodes().OfType<ConstructorDeclarationSyntax>())
        {
            int paramCount = ctor.ParameterList.Parameters.Count;
            if (paramCount > maxParams)
            {
                AddFeedback(feedback, "MCPR002", "Design", CodeFeedbackSeverity.Warning,
                    $"Constructor has {paramCount} parameters (max recommended: {maxParams}). Consider using a parameter object or builder pattern.",
                    filePath, ctor.Identifier.GetLocation());
            }
        }
    }

    private static void CheckClassLength(SyntaxNode root, string filePath, List<CodeFeedback> feedback)
    {
        const int maxLines = 300;

        foreach (var classDecl in root.DescendantNodes().OfType<ClassDeclarationSyntax>())
        {
            var lineSpan = classDecl.GetLocation().GetLineSpan();
            int lines = lineSpan.EndLinePosition.Line - lineSpan.StartLinePosition.Line + 1;
            if (lines > maxLines)
            {
                AddFeedback(feedback, "MCPR003", "Maintainability", CodeFeedbackSeverity.Warning,
                    $"Class '{classDecl.Identifier.Text}' is {lines} lines long (max recommended: {maxLines}). Consider splitting into smaller classes.",
                    filePath, classDecl.Identifier.GetLocation());
            }
        }
    }

    private static void CheckNestedDepth(SyntaxNode root, string filePath, List<CodeFeedback> feedback)
    {
        const int maxDepth = 4;

        foreach (var method in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
        {
            CheckNestedDepthRecursive(method.Body, 0, maxDepth, method.Identifier.Text, filePath, feedback);
        }
    }

    private static void CheckNestedDepthRecursive(SyntaxNode? node, int depth, int maxDepth, string methodName, string filePath, List<CodeFeedback> feedback)
    {
        if (node is null) return;

        foreach (var child in node.ChildNodes())
        {
            bool isNesting = child is IfStatementSyntax or ForStatementSyntax or ForEachStatementSyntax
                or WhileStatementSyntax or DoStatementSyntax or SwitchStatementSyntax or TryStatementSyntax;

            int newDepth = isNesting ? depth + 1 : depth;

            if (newDepth > maxDepth && isNesting)
            {
                AddFeedback(feedback, "MCPR004", "Complexity", CodeFeedbackSeverity.Warning,
                    $"Deep nesting (depth {newDepth}) in method '{methodName}'. Consider early returns, guard clauses, or extracting methods to reduce complexity.",
                    filePath, child.GetLocation());
                return; // Only report once per method
            }

            CheckNestedDepthRecursive(child, newDepth, maxDepth, methodName, filePath, feedback);
        }
    }

    private static void CheckEmptyCatchBlocks(SyntaxNode root, string filePath, List<CodeFeedback> feedback)
    {
        foreach (var catchClause in root.DescendantNodes().OfType<CatchClauseSyntax>())
        {
            if (catchClause.Block.Statements.Count == 0)
            {
                AddFeedback(feedback, "MCPR005", "Reliability", CodeFeedbackSeverity.Warning,
                    "Empty catch block swallows exceptions silently. At minimum, log the exception or add a comment explaining why it is intentionally ignored.",
                    filePath, catchClause.CatchKeyword.GetLocation());
            }
        }
    }

    private static void CheckPublicFieldsOnClasses(SyntaxNode root, string filePath, List<CodeFeedback> feedback)
    {
        foreach (var classDecl in root.DescendantNodes().OfType<ClassDeclarationSyntax>())
        {
            foreach (var field in classDecl.Members.OfType<FieldDeclarationSyntax>())
            {
                bool isPublic = field.Modifiers.Any(SyntaxKind.PublicKeyword);
                bool isConst = field.Modifiers.Any(SyntaxKind.ConstKeyword);
                bool isStatic = field.Modifiers.Any(SyntaxKind.StaticKeyword);
                bool isReadonly = field.Modifiers.Any(SyntaxKind.ReadOnlyKeyword);

                if (isPublic && !isConst && !(isStatic && isReadonly))
                {
                    var varName = field.Declaration.Variables.First().Identifier.Text;
                    AddFeedback(feedback, "MCPR006", "Encapsulation", CodeFeedbackSeverity.Warning,
                        $"Public mutable field '{varName}' breaks encapsulation. Use a property instead.",
                        filePath, field.GetLocation());
                }
            }
        }
    }

    private static void CheckMagicNumbers(SyntaxNode root, string filePath, SemanticModel semanticModel, List<CodeFeedback> feedback)
    {
        // Common acceptable numeric literals
        var acceptableValues = new HashSet<string> { "0", "1", "2", "-1", "0.0", "1.0", "0f", "1f", "100" };

        foreach (var literal in root.DescendantNodes().OfType<LiteralExpressionSyntax>())
        {
            if (literal.Kind() is not (SyntaxKind.NumericLiteralExpression)) continue;
            if (acceptableValues.Contains(literal.Token.Text)) continue;

            // Skip if inside const/readonly field or enum
            var containingMember = literal.Ancestors().FirstOrDefault(a =>
                a is FieldDeclarationSyntax or EnumDeclarationSyntax or AttributeSyntax or ParameterSyntax);

            if (containingMember is FieldDeclarationSyntax fieldDecl &&
                (fieldDecl.Modifiers.Any(SyntaxKind.ConstKeyword) || fieldDecl.Modifiers.Any(SyntaxKind.ReadOnlyKeyword)))
                continue;

            if (containingMember is EnumDeclarationSyntax or AttributeSyntax or ParameterSyntax)
                continue;

            // Skip if it's in a variable declarator with a const-like name (ALL_CAPS or PascalCase)
            var varDeclarator = literal.Ancestors().OfType<VariableDeclaratorSyntax>().FirstOrDefault();
            if (varDeclarator != null)
            {
                var localDecl = varDeclarator.Ancestors().OfType<LocalDeclarationStatementSyntax>().FirstOrDefault();
                if (localDecl != null && localDecl.Modifiers.Any(SyntaxKind.ConstKeyword))
                    continue;
            }

            AddFeedback(feedback, "MCPR007", "Maintainability", CodeFeedbackSeverity.Info,
                $"Magic number '{literal.Token.Text}' found. Consider extracting to a named constant for clarity.",
                filePath, literal.GetLocation());
        }
    }

    private static void CheckGodClass(SyntaxNode root, string filePath, List<CodeFeedback> feedback)
    {
        const int maxMethods = 20;
        const int maxProperties = 20;

        foreach (var classDecl in root.DescendantNodes().OfType<ClassDeclarationSyntax>())
        {
            int methodCount = classDecl.Members.OfType<MethodDeclarationSyntax>().Count();
            int propCount = classDecl.Members.OfType<PropertyDeclarationSyntax>().Count();

            if (methodCount > maxMethods)
            {
                AddFeedback(feedback, "MCPR008", "Design", CodeFeedbackSeverity.Warning,
                    $"Class '{classDecl.Identifier.Text}' has {methodCount} methods (max recommended: {maxMethods}). This may indicate the class has too many responsibilities (God Class). Consider splitting by responsibility.",
                    filePath, classDecl.Identifier.GetLocation());
            }

            if (propCount > maxProperties)
            {
                AddFeedback(feedback, "MCPR009", "Design", CodeFeedbackSeverity.Info,
                    $"Class '{classDecl.Identifier.Text}' has {propCount} properties (max recommended: {maxProperties}). Consider if this class is a data bag that could be split.",
                    filePath, classDecl.Identifier.GetLocation());
            }
        }
    }

    private static void CheckMutableStaticFields(SyntaxNode root, string filePath, List<CodeFeedback> feedback)
    {
        foreach (var field in root.DescendantNodes().OfType<FieldDeclarationSyntax>())
        {
            bool isStatic = field.Modifiers.Any(SyntaxKind.StaticKeyword);
            bool isReadonly = field.Modifiers.Any(SyntaxKind.ReadOnlyKeyword);
            bool isConst = field.Modifiers.Any(SyntaxKind.ConstKeyword);

            if (isStatic && !isReadonly && !isConst)
            {
                var varName = field.Declaration.Variables.First().Identifier.Text;
                AddFeedback(feedback, "MCPR010", "Thread Safety", CodeFeedbackSeverity.Warning,
                    $"Mutable static field '{varName}' is not thread-safe. Consider making it readonly, using a thread-safe collection, or using locks.",
                    filePath, field.GetLocation());
            }
        }
    }

    private static void CheckStringConcatInLoop(SyntaxNode root, string filePath, SemanticModel semanticModel, List<CodeFeedback> feedback)
    {
        var loops = root.DescendantNodes().Where(n =>
            n is ForStatementSyntax or ForEachStatementSyntax or WhileStatementSyntax or DoStatementSyntax);

        foreach (var loop in loops)
        {
            var assignments = loop.DescendantNodes().OfType<AssignmentExpressionSyntax>()
                .Where(a => a.Kind() == SyntaxKind.AddAssignmentExpression);

            foreach (var assignment in assignments)
            {
                var typeInfo = semanticModel.GetTypeInfo(assignment.Left);
                if (typeInfo.Type?.SpecialType == SpecialType.System_String)
                {
                    AddFeedback(feedback, "MCPR011", "Performance", CodeFeedbackSeverity.Warning,
                        "String concatenation using += inside a loop is O(n\u00b2). Use StringBuilder instead.",
                        filePath, assignment.GetLocation());
                }
            }
        }
    }

    private static void CheckDisposableNotDisposed(SyntaxNode root, string filePath, SemanticModel semanticModel, List<CodeFeedback> feedback)
    {
        foreach (var localDecl in root.DescendantNodes().OfType<LocalDeclarationStatementSyntax>())
        {
            if (localDecl.UsingKeyword.IsKind(SyntaxKind.UsingKeyword)) continue;

            // Check if inside a using statement already
            if (localDecl.Ancestors().Any(a => a is UsingStatementSyntax)) continue;

            foreach (var variable in localDecl.Declaration.Variables)
            {
                if (variable.Initializer is null) continue;

                var typeInfo = semanticModel.GetTypeInfo(variable.Initializer.Value);
                if (typeInfo.Type is null) continue;

                bool isDisposable = typeInfo.Type.AllInterfaces.Any(i =>
                    i.ToDisplayString() == "System.IDisposable" ||
                    i.ToDisplayString() == "System.IAsyncDisposable");

                if (isDisposable)
                {
                    AddFeedback(feedback, "MCPR012", "Reliability", CodeFeedbackSeverity.Warning,
                        $"Variable '{variable.Identifier.Text}' is IDisposable but not in a using statement. This may cause resource leaks.",
                        filePath, variable.GetLocation());
                }
            }
        }
    }

    private static void CheckAsyncVoidMethods(SyntaxNode root, string filePath, List<CodeFeedback> feedback)
    {
        foreach (var method in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
        {
            bool isAsync = method.Modifiers.Any(SyntaxKind.AsyncKeyword);
            bool returnsVoid = method.ReturnType is PredefinedTypeSyntax pts &&
                               pts.Keyword.IsKind(SyntaxKind.VoidKeyword);

            if (!isAsync || !returnsVoid) continue;

            // Event handlers are acceptable async void
            bool isEventHandler = method.ParameterList.Parameters.Count == 2 &&
                method.ParameterList.Parameters[0].Type?.ToString() == "object";

            if (!isEventHandler)
            {
                AddFeedback(feedback, "MCPR013", "Reliability", CodeFeedbackSeverity.Error,
                    $"Method '{method.Identifier.Text}' is async void. Exceptions in async void methods crash the process. Use async Task instead.",
                    filePath, method.Identifier.GetLocation());
            }
        }
    }

    private static void CheckUnusedParameters(SyntaxNode root, string filePath, SemanticModel semanticModel, List<CodeFeedback> feedback)
    {
        foreach (var method in root.DescendantNodes().OfType<MethodDeclarationSyntax>())
        {
            if (method.Body is null && method.ExpressionBody is null) continue;

            // Skip interface implementations, overrides, and abstract methods
            if (method.Modifiers.Any(SyntaxKind.OverrideKeyword) ||
                method.Modifiers.Any(SyntaxKind.AbstractKeyword))
                continue;

            // Skip methods with only 0 or no parameters
            if (method.ParameterList.Parameters.Count == 0) continue;

            var body = (SyntaxNode?)method.Body ?? method.ExpressionBody;
            if (body is null) continue;

            var identifiers = body.DescendantNodes()
                .OfType<IdentifierNameSyntax>()
                .Select(i => i.Identifier.Text)
                .ToHashSet();

            foreach (var param in method.ParameterList.Parameters)
            {
                string paramName = param.Identifier.Text;
                if (paramName.StartsWith("_")) continue; // Intentionally unused

                if (!identifiers.Contains(paramName))
                {
                    AddFeedback(feedback, "MCPR014", "Maintainability", CodeFeedbackSeverity.Info,
                        $"Parameter '{paramName}' in method '{method.Identifier.Text}' appears to be unused. Remove it or prefix with '_' if intentionally unused.",
                        filePath, param.GetLocation());
                }
            }
        }
    }

    private static void AddFeedback(
        List<CodeFeedback> feedback, string ruleId, string category,
        CodeFeedbackSeverity severity, string message, string filePath, Location location)
    {
        var lineSpan = location.GetLineSpan();
        feedback.Add(new CodeFeedback
        {
            RuleId = ruleId,
            Category = category,
            Severity = severity,
            Message = message,
            FilePath = filePath,
            LineStart = lineSpan.StartLinePosition.Line + 1,
            LineEnd = lineSpan.EndLinePosition.Line + 1
        });
    }
}
