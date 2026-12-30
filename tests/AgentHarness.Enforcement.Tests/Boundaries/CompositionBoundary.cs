using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis;

namespace AgentHarness.Enforcement.Tests.Boundaries;

internal static class CompositionBoundary
{
    private const string Wiring = "AHS001 Use RuntimeFactory instead of constructing runtime adapters or a runner.";
    private const string Entry = "AHS002 Route session and tool calls through the Studio hosting adapters.";
    private const string Outcome = "AHS003 Present the runtime outcome and review requirement without deciding them in Studio.";

    internal static string[] FindConstructions(IEnumerable<(string File, string Text)> sources)
    {
        var trees = sources.Select(source => CSharpSyntaxTree.ParseText(source.Text, path: source.File));

        var framework = ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator);

        var references = framework.Distinct().Select(path => MetadataReference.CreateFromFile(path));

        var compilation = CSharpCompilation.Create("Fixture", trees, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary));

        var findings = Inspect(compilation);

        return findings;
    }

    internal static string[] Inspect(CSharpCompilation compilation)
    {
        var errors = compilation.GetDiagnostics().Where(item => item.Severity == DiagnosticSeverity.Error).ToArray();

        if (errors.Length != 0)
        {
            throw new InvalidDataException(string.Join(Environment.NewLine, errors.Select(error => error.ToString())));
        }

        var violations = new List<string>();

        foreach (var tree in compilation.SyntaxTrees)
        {
            var model = compilation.GetSemanticModel(tree);

            foreach (var node in tree.GetRoot().DescendantNodes())
            {
                string? violation = Check(model, node);

                if (violation != null)
                {
                    violations.Add($"{violation} {node.GetLocation().GetLineSpan()}");
                }
            }
        }

        var result = violations.ToArray();

        return result;
    }

    private static string? Check(SemanticModel model, SyntaxNode node)
    {
        if (node is BaseObjectCreationExpressionSyntax creation)
        {
            var type = model.GetTypeInfo(creation).Type as INamedTypeSymbol;

            var diagnostic = CheckConstruction(type, model, node);

            return diagnostic;
        }

        if (node is WithExpressionSyntax copy && model.GetTypeInfo(copy).Type?.ToDisplayString() == "AgentHarness.Domain.State")
        {
            return Outcome;
        }

        if (node is AssignmentExpressionSyntax assignment && IsReview(model, assignment))
        {
            var diagnostic = CheckReview(model, assignment.Right);

            return diagnostic;
        }

        if (node is SimpleNameSyntax name)
        {
            var symbol = model.GetSymbolInfo(name).Symbol;

            var diagnostic = CheckMember(symbol, model, node);

            return diagnostic;
        }

        return null;
    }

    private static bool IsReview(SemanticModel model, AssignmentExpressionSyntax assignment)
    {
        var symbol = model.GetSymbolInfo(assignment.Left).Symbol;

        bool review = symbol?.ToDisplayString() == "AgentHarness.Chat.Models.ChatMessage.RequiresWorkspaceReview";

        return review;
    }

    private static string? CheckReview(SemanticModel model, ExpressionSyntax value)
    {
        if (value.IsKind(SyntaxKind.TrueLiteralExpression))
        {
            return null;
        }

        if (value is BinaryExpressionSyntax fallback && fallback.IsKind(SyntaxKind.CoalesceExpression)
            && fallback.Right.IsKind(SyntaxKind.TrueLiteralExpression))
        {
            value = fallback.Left;
        }

        if (value is ConditionalAccessExpressionSyntax access)
        {
            value = access.WhenNotNull;
        }

        var property = model.GetSymbolInfo(value).Symbol;

        if (property?.ToDisplayString() == "AgentHarness.Domain.State.RequiresWorkspaceReview")
        {
            return null;
        }

        return Outcome;
    }

    private static string? CheckConstruction(INamedTypeSymbol? type, SemanticModel model, SyntaxNode node)
    {
        bool adapter = type?.ContainingAssembly?.Name == "AgentHarness.Adapters"
            && type.AllInterfaces.Any(contract => contract.ContainingAssembly.Name == "AgentHarness.Ports");

        if (adapter || type?.ContainingAssembly?.Name == "AgentHarness.Application")
        {
            return Wiring;
        }

        string? result = type?.ToDisplayString() switch
        {
            "AgentHarness.Domain.State" => Outcome,
            "AgentHarness.Composition.RuntimeFactory" when !IsHost(model, node) => Entry,
            _ => null
        };

        return result;
    }

    private static string? CheckMember(ISymbol? symbol, SemanticModel model, SyntaxNode node)
    {
        string? owner = symbol?.ContainingType?.ToDisplayString();

        if (symbol is IFieldSymbol && owner == "AgentHarness.Domain.TaskOutcome")
        {
            if (node.Parent?.Parent is BinaryExpressionSyntax comparison && comparison.IsKind(SyntaxKind.NotEqualsExpression))
            {
                return null;
            }

            return Outcome;
        }

        if (symbol is not IMethodSymbol method)
        {
            return null;
        }

        string? result = owner switch
        {
            "AgentHarness.Domain.CompletionEvaluator" when method.Name != "Outstanding" => Outcome,
            "AgentHarness.Domain.SessionTransitions" or "AgentHarness.Domain.SessionRecovery" => Outcome,
            "AgentHarness.Ports.Inbound.IRecoverSession" => Entry,
            "AgentHarness.Ports.Inbound.IAgentRunner" or "AgentHarness.Composition.RuntimeFactory" when !IsHost(model, node) => Entry,
            "AgentHarness.Ports.Outbound.IModelProvider" or "AgentHarness.Ports.Outbound.ISessionStore" => Entry,
            "AgentHarness.Ports.Outbound.IToolSet" => Entry,
            _ => null
        };

        return result;
    }

    private static bool IsHost(SemanticModel model, SyntaxNode node)
    {
        string? type = model.GetEnclosingSymbol(node.SpanStart)?.ContainingType?.ToDisplayString();

        bool host = type is "AgentHarness.StudioAdapters.Hosting.ChatAgentHost" or "AgentHarness.StudioAdapters.Hosting.ChatRuntime";

        bool approved = host && model.Compilation.AssemblyName == "AgentHarness.StudioAdapters";

        return approved;
    }
}
