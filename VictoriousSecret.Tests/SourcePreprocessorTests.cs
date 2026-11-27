public class SourcePreprocessorTests
{
    private static IEnumerable<ExtractedLiteral> ExtractPython(string content) =>
        new SourcePreprocessor().Extract(new SourceFile("settings.py", content, "test-commit"));

    [Fact]
    public void ExtractsStaticAssignmentsUsingNamesAndSourceLines()
    {
        var source = """"
            # ignored = "secret"
            """ignored = "secret" """
            password = 'välue\n'
            config.api_key: str = (
                r"literal\path"
            )
            token = "first" "second"
            """";

        Assert.Equal(
            new[]
            {
                new ExtractedLiteral(@"välue\n", "password", "settings.py", 3),
                new ExtractedLiteral(@"literal\path", "api_key", "settings.py", 5),
                new ExtractedLiteral("firstsecond", "token", "settings.py", 7)
            },
            ExtractPython(source));
    }

    [Fact]
    public void ExtractsOnlyStaticDictionaryEntries()
    {
        var source = """
            stub = {}
            config = {
                "api_key":
                    "literal",
                "missing": None,
                "runtime": os.getenv("KEY", "other"),
                dynamic_key: "not a literal key",
                "placeholder": "{{ name }}",
                "empty": '',
                "with_text": "prefix-${OTHER}"
            }
            """;

        Assert.Equal(
            new[]
            {
                new ExtractedLiteral("literal", "api_key", "settings.py", 4),
                new ExtractedLiteral("prefix-${OTHER}", "with_text", "settings.py", 10)
            },
            ExtractPython(source));
    }

    [Theory]
    [InlineData("os.getenv('API_KEY', 'fallback')")]
    [InlineData("getenv('API_KEY', default='fallback')")]
    [InlineData("os . environ . get('API_KEY', 'fallback')")]
    [InlineData("environ.get('API_KEY', 'fallback')")]
    [InlineData("env.get('API_KEY', 'fallback')")]
    [InlineData("get_secret_value('secret-id', default='fallback')")]
    [InlineData("client.get_secret_value(SecretId='secret-id', default='fallback')")]
    public void ExtractsExplicitDefaultsFromRecognizedCalls(string expression)
    {
        Assert.Equal(new ExtractedLiteral("fallback", "api_key", "settings.py", 1),
            Assert.Single(ExtractPython($"api_key = {expression}")));
    }

    [Theory]
    [InlineData("os.getenv('LOOKUP_KEY')")]
    [InlineData("os.getenv('LOOKUP_KEY', default=from_config)")]
    [InlineData("os.getenv('LOOKUP_KEY', default='${SOME_NAME}')")]
    [InlineData("os.getenv('LOOKUP_KEY', None)")]
    [InlineData("os.getenv('LOOKUP_KEY') or 'literal'")]
    [InlineData("client.get_secret_value('secret-id', 'version-id')")]
    [InlineData("client.get_secret_value(SecretId='secret-id', VersionStage='stage')")]
    [InlineData("other.get('LOOKUP_KEY', 'literal')")]
    [InlineData("other.getenv('LOOKUP_KEY', 'literal')")]
    [InlineData("run(key='literal', default='literal')")]
    [InlineData("env.get(*args, 'literal', 'could be third')")]
    [InlineData("f'{value}suffix'")]
    [InlineData("b'bytes'")]
    [InlineData("'first' + 'second'")]
    [InlineData("'${SOME_NAME}'")]
    [InlineData("'{{ name }}'")]
    [InlineData("''")]
    public void IgnoresExpressionsWithoutAnEligibleLiteral(string expression) =>
        Assert.Empty(ExtractPython($"api_key = {expression}"));

    [Fact]
    public void ReportsDefaultLineAndKeepsRecoverableAssignments()
    {
        var source = """
            broken = )
            api_key = os.getenv(
                "LOOKUP_KEY",
                default="literal"
            )
            """;

        Assert.Equal(new ExtractedLiteral("literal", "api_key", "settings.py", 4),
            Assert.Single(ExtractPython(source)));
    }

    [Fact]
    public void OnlyTheDefaultReachesProviderClassification()
    {
        const string token = "sk_test_" + "Aa01234567";
        var source = $"""
            api_key = os.getenv("{token}")
            api_key = os.getenv("LOOKUP_KEY", "{token}")
            """;
        var detector = new SecretDetector(new SourcePreprocessor(), new ProviderClassifier());
        var finding = Assert.Single(detector.Detect(new SourceFile("settings.py", source, "test-commit")));

        Assert.Equal(2, finding.LineNumber);
        Assert.Equal("Stripe", finding.Provider);
        Assert.Equal("ProviderPattern", finding.DetectionMethod);
    }

    [Theory]
    [InlineData("settings.json", "{ \"api_key\": \"literal\" }")]
    [InlineData("settings.yaml", "api_key: literal")]
    [InlineData(".env", "api_key=literal")]
    [InlineData("settings.cs", "var api_key = \"literal\";")]
    public void KeepsExistingExtractionForOtherFileTypes(string path, string source)
    {
        var literal = Assert.Single(new SourcePreprocessor().Extract(new SourceFile(path, source, "test-commit")));
        Assert.Equal(new ExtractedLiteral("literal", "api_key", path, 1), literal);
    }
}
