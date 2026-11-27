using System.Text.RegularExpressions;
using TreeSitter;

internal static class PythonLiteralExtractor
{
    private static readonly Regex Placeholder = new(
        @"\A(?:\$\{[A-Za-z_][A-Za-z0-9_]*\}|\{\{\s*[A-Za-z_][A-Za-z0-9_]*\s*\}\})\z",
        RegexOptions.CultureInvariant | RegexOptions.NonBacktracking);

    internal static IEnumerable<ExtractedLiteral> Extract(SourceFile file)
    {
        using var language = new Language("Python");
        using var parser = new Parser(language);
        using var tree = parser.Parse(file.Content)
            ?? throw new InvalidOperationException("The Python parser did not return a syntax tree.");

        var pending = new Stack<Node>();
        pending.Push(tree.RootNode);
        while (pending.TryPop(out var node))
        {
            if (node.IsExtra || node.IsError || node.IsMissing || node.Type is "string" or "concatenated_string")
                continue;

            if (node.Type == "assignment" && !node.HasError)
            {
                foreach (var literal in ExtractAssignment(node, file.Path))
                    yield return literal;
            }

            var children = node.NamedChildren;
            for (int index = children.Count - 1; index >= 0; index--)
                pending.Push(children[index]);
        }
    }

    private static IEnumerable<ExtractedLiteral> ExtractAssignment(Node assignment, string path)
    {
        var target = assignment.GetChildForField("left");
        var value = Unwrap(assignment.GetChildForField("right"));

        if (value?.Type == "dictionary")
        {
            foreach (var entry in value.NamedChildren)
            {
                if (entry.Type == "pair" &&
                    ReadString(Unwrap(entry.GetChildForField("key"))) is { } key &&
                    CreateLiteral(Unwrap(entry.GetChildForField("value")), key, path) is { } literal)
                {
                    yield return literal;
                }
            }

            yield break;
        }

        string? name = target?.Type switch
        {
            "identifier" => target.Text,
            "attribute" => target.GetChildForField("attribute")?.Text,
            _ => null
        };
        if (name is null)
            yield break;

        if (value?.Type == "call")
            value = GetLookupDefault(value);

        if (CreateLiteral(value, name, path) is { } candidate)
            yield return candidate;
    }

    private static Node? GetLookupDefault(Node call)
    {
        var function = Unwrap(call.GetChildForField("function"));
        string? methodName = function?.Type switch
        {
            "identifier" => function.Text,
            "attribute" => function.GetChildForField("attribute")?.Text,
            _ => null
        };
        bool supportsPositionalDefault = DottedName(function) is
            "os.getenv" or "getenv" or "os.environ.get" or "environ.get" or "env.get";
        if (!supportsPositionalDefault && methodName != "get_secret_value")
            return null;

        var arguments = call.GetChildForField("arguments");
        if (arguments?.Type != "argument_list")
            return null;

        Node? positionalDefault = null;
        int position = 0;
        foreach (var argument in arguments.NamedChildren)
        {
            if (argument.IsExtra)
                continue;
            if (argument.Type == "keyword_argument")
            {
                if (argument.GetChildForField("name")?.Text == "default")
                    return Unwrap(argument.GetChildForField("value"));

                continue;
            }
            if (argument.Type is "list_splat" or "dictionary_splat")
                supportsPositionalDefault = false;
            else if (supportsPositionalDefault && ++position == 2)
                positionalDefault = Unwrap(argument);
        }

        return positionalDefault;
    }

    private static string? DottedName(Node? node, int remainingParts = 3)
    {
        if (node?.Type == "identifier")
            return node.Text;
        if (node?.Type != "attribute" || remainingParts <= 1)
            return null;

        string? owner = DottedName(node.GetChildForField("object"), remainingParts - 1);
        string? member = node.GetChildForField("attribute")?.Text;
        return owner is not null && member is not null ? $"{owner}.{member}" : null;
    }

    private static Node? Unwrap(Node? node)
    {
        while (node?.Type == "parenthesized_expression")
            node = node.NamedChildren.FirstOrDefault(child => !child.IsExtra);

        return node;
    }

    private static ExtractedLiteral? CreateLiteral(Node? node, string name, string path)
    {
        string? value = ReadString(node);
        return !string.IsNullOrEmpty(value) && !Placeholder.IsMatch(value)
            ? new ExtractedLiteral(value, name, path, node!.StartPosition.Row + 1)
            : null;
    }

    private static string? ReadString(Node? node)
    {
        if (node?.Type == "concatenated_string")
        {
            var value = new System.Text.StringBuilder();
            foreach (var child in node.NamedChildren)
            {
                if (child.IsExtra)
                    continue;
                if (ReadString(child) is not { } part)
                    return null;

                value.Append(part);
            }

            return value.ToString();
        }

        if (node?.Type != "string" ||
            node.FirstNamedChild is not { Type: "string_start" } start ||
            node.LastNamedChild is not { Type: "string_end" } end)
        {
            return null;
        }

        string opening = start.Text;
        if (opening.Length == 0 || opening[0] is not ('\'' or '"' or 'r' or 'R' or 'u' or 'U'))
            return null;

        return node.Text[opening.Length..^end.Text.Length];
    }
}
