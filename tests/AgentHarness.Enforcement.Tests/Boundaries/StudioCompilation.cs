using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis;

namespace AgentHarness.Enforcement.Tests.Boundaries;

internal sealed class StudioCompilation(string project)
{
    private static readonly string Configuration =
        typeof(StudioCompilation).Assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()!.Configuration;

    private readonly string _manifest =
        Path.Combine(SolutionRoot.FindRoot(), "src", project, "obj", Configuration, "StudioBoundary");

    internal CSharpCompilation Read()
    {
        var options = new CSharpParseOptions(preprocessorSymbols: File.ReadAllLines(_manifest + ".defines"));

        var sources = File.ReadLines(_manifest + ".sources")
            .Select(file => CSharpSyntaxTree.ParseText(File.ReadAllText(file), options, file));

        var references = File.ReadLines(_manifest + ".references").Select(file => MetadataReference.CreateFromFile(file));

        var compilation = CSharpCompilation.Create(project, sources, references,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, allowUnsafe: true));

        if (!compilation.SyntaxTrees.Any())
        {
            throw new InvalidDataException("No compiler inputs for " + project);
        }

        return compilation;
    }

    internal IEnumerable<string> AssemblyReferences()
    {
        var file = File.ReadAllText(_manifest + ".assembly").Trim();

        using var binary = File.OpenRead(file);

        using var pe = new PEReader(binary);

        var metadata = pe.GetMetadataReader();

        foreach (var handle in metadata.AssemblyReferences)
        {
            var reference = metadata.GetAssemblyReference(handle);

            yield return metadata.GetString(reference.Name);
        }
    }
}
