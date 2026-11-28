using System.Collections.Frozen;
using TreeSitter;

internal static class SyntaxRegistry
{
    private static readonly Lazy<FrozenDictionary<string, SyntaxRules>> Entries = new(() =>
        new Dictionary<string, SyntaxRules>(StringComparer.OrdinalIgnoreCase)
        {
            [".py"] = new("Python", ["assignment"], ["string", "concatenated_string"],
                PythonExtractionRules.ExtractAssignment),
            [".js"] = new("JavaScript", ["variable_declarator", "assignment_expression"], ["string", "template_string"],
                JavaScriptExtractionRules.ExtractAssignment)
        }.ToFrozenDictionary(StringComparer.OrdinalIgnoreCase));

    internal static void Initialize() => _ = Entries.Value;

    internal static SyntaxRules? Find(string extension) => Entries.Value.GetValueOrDefault(extension);
}

internal sealed class SyntaxRules(string grammarName, string[] assignmentTypes, string[] literalTypes,
    Func<Node, IEnumerable<SyntaxLiteral>> select)
{
    // Native grammars are shared. Each file gets its own parser.
    internal Lazy<Language> Grammar { get; } = new(() => new Language(grammarName));

    internal bool IsAssignment(string nodeType) => assignmentTypes.Contains(nodeType);
    internal bool IsLiteral(string nodeType) => literalTypes.Contains(nodeType);
    internal IEnumerable<SyntaxLiteral> Select(Node node) => select(node);
}
