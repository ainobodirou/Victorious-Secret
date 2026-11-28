using System.Text.RegularExpressions;
using TreeSitter;

internal readonly record struct SyntaxLiteral(Node Source, string Name, string Value);

internal static class TreeSitterSourceExtractor
{
    private static readonly Regex Placeholder = new(
        @"\A(?:\$\{[A-Za-z_][A-Za-z0-9_]*\}|\{\{\s*[A-Za-z_][A-Za-z0-9_]*\s*\}\})\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    internal static IEnumerable<ExtractedLiteral> Extract(SourceFile file, SyntaxRules rules)
    {
        using var parser = new Parser(rules.Grammar.Value);
        using var tree = parser.Parse(file.Content)
            ?? throw new InvalidOperationException($"Could not parse source file '{file.Path}'.");

        var pending = new Stack<Node>();
        pending.Push(tree.RootNode);
        while (pending.TryPop(out var node))
        {
            if (node.IsExtra || node.IsError || node.IsMissing)
                continue;

            string nodeType = node.Type;
            if (rules.IsLiteral(nodeType))
                continue;

            if (rules.IsAssignment(nodeType) && !node.HasError)
            {
                foreach (var literal in rules.Select(node))
                {
                    if (literal.Value.Length > 0 && !Placeholder.IsMatch(literal.Value))
                    {
                        yield return new ExtractedLiteral(
                            literal.Value, literal.Name, file.Path, literal.Source.StartPosition.Row + 1);
                    }
                }
            }

            var children = node.NamedChildren;
            for (int index = children.Count - 1; index >= 0; index--)
                pending.Push(children[index]);
        }
    }
}
