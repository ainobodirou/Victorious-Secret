using TreeSitter;

internal static class JavaScriptExtractionRules
{
    internal static IEnumerable<SyntaxLiteral> ExtractAssignment(Node assignment)
    {
        bool isDeclaration = assignment.Type == "variable_declarator";
        var target = assignment.GetChildForField(isDeclaration ? "name" : "left");
        var value = assignment.GetChildForField(isDeclaration ? "value" : "right");

        if (value?.Type == "object")
        {
            foreach (var literal in ExtractObject(value))
                yield return literal;
            yield break;
        }

        string? name = target?.Type switch
        {
            "identifier" => target.Text,
            "member_expression" => target.GetChildForField("property")?.Text,
            _ => null
        };

        if (value?.Type == "binary_expression" && value.GetChildForField("operator")?.Text == "??"
            && IsEnvironmentReference(value.GetChildForField("left")))
        {
            value = value.GetChildForField("right");
        }

        if (name is not null && ReadString(value) is { } text)
            yield return new SyntaxLiteral(value!, name, text);
    }

    private static IEnumerable<SyntaxLiteral> ExtractObject(Node value)
    {
        foreach (var entry in value.NamedChildren)
        {
            if (entry.Type != "pair")
                continue;

            var key = entry.GetChildForField("key");
            string? name = key?.Type == "property_identifier" ? key.Text : ReadString(key);
            var entryValue = entry.GetChildForField("value");
            if (name is not null && ReadString(entryValue) is { } text)
                yield return new SyntaxLiteral(entryValue!, name, text);
        }
    }

    private static string? ReadString(Node? node) => node?.Type == "string" ? node.Text[1..^1] : null;

    private static bool IsEnvironmentReference(Node? node)
    {
        if (node?.Type != "member_expression")
            return false;

        var receiver = node.GetChildForField("object");
        return receiver?.Type == "member_expression"
            && receiver.GetChildForField("object") is { Type: "identifier", Text: "process" }
            && receiver.GetChildForField("property")?.Text == "env";
    }
}
