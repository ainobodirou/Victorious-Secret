using System.Text.RegularExpressions;

public class SourcePreprocessor
{
    private static readonly Regex MatchPattern = new(
    """["']?(?<name>\w+)["']?[ \t]*[=:][ \t]*(?:"(?<value>(?:\\[^\r\n]|[^"\\\r\n])*)"|'(?<value>(?:\\[^\r\n]|[^'\\\r\n])*)'|(?<value>[^"'\s;,}\]]+))""",
    RegexOptions.Compiled,
    TimeSpan.FromMilliseconds(200)
    );
    
    public IEnumerable<ExtractedLiteral> Extract(SourceFile file) =>
        string.Equals(Path.GetExtension(file.Path), ".py", StringComparison.OrdinalIgnoreCase)
            ? PythonLiteralExtractor.Extract(file)
            : ExtractText(file);

    private static IEnumerable<ExtractedLiteral> ExtractText(SourceFile file)
    {
        foreach(Match match in MatchPattern.Matches(file.Content))
        {
            string value = match.Groups["value"].Value;
            string variableName = match.Groups["name"].Value;
            
            // Calculate the captured match lineNumber
            int charIndex = match.Groups["value"].Index;
            int lineNumber = 1;
            for (int i = 0; i < charIndex; i++)
            {
                if (file.Content[i] == '\n')
                {
                    lineNumber ++;
                }
                
            }

            yield return new ExtractedLiteral(
                value,
                variableName,
                file.Path,
                lineNumber
            );
        }
    }
}
