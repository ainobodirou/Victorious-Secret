public class JavaScriptExtractionTests
{
    private static SourceFile JavaScript(string source) => new("settings.js", source, "test-commit");

    [Theory]
    [InlineData("settings.js")]
    [InlineData("settings.JS")]
    public void ExtractsStringAssignmentsObjectEntriesAndEnvironmentDefaults(string path)
    {
        var source = """
            // ignored = "comment text"
            const password = "literal";
            config.api_key = 'assigned';
            const fallback = process.env.API_KEY ??
              "default";
            const settings = {
              password: "object value",
              "api_key": 'other object value',
              runtime: process.env.SECRET
            };
            """;
        var actual = new SourcePreprocessor().Extract(new SourceFile(path, source, "test-commit")).ToArray();

        Assert.Equal(
            new[]
            {
                new ExtractedLiteral("literal", "password", path, 2),
                new ExtractedLiteral("assigned", "api_key", path, 3),
                new ExtractedLiteral("default", "fallback", path, 5),
                new ExtractedLiteral("object value", "password", path, 7),
                new ExtractedLiteral("other object value", "api_key", path, 8)
            },
            actual);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("process.env.API_KEY")]
    [InlineData("settings.env.API_KEY ?? 'unrelated'")]
    [InlineData("produce('LOOKUP_KEY', 'unrelated')")]
    [InlineData("process.env.API_KEY ?? readDefault()")]
    [InlineData("'{{ name }}'")]
    [InlineData("process.env.API_KEY ?? '${API_KEY}'")]
    [InlineData("`prefix-${name}`")]
    [InlineData("'a' + 'b'")]
    public void IgnoresStubsLookupsPlaceholdersAndComputedValues(string expression) =>
        Assert.Empty(new SourcePreprocessor().Extract(JavaScript($"const api_key = {expression};")));

    [Fact]
    public void RegexRunsOnlyOnRegistryMiss()
    {
        const string content = """const api_key = lookup("LOOKUP_ID");""";
        var preprocessor = new SourcePreprocessor();

        Assert.Empty(preprocessor.Extract(new SourceFile("settings.js", content, "test-commit")));
        Assert.NotEmpty(preprocessor.Extract(new SourceFile("settings.txt", content, "test-commit")));
    }

    [Fact]
    public void RecoversValidAssignmentsFromMalformedJavaScript()
    {
        var source = """
            const broken = ;
            const api_key = "kept";
            """;

        Assert.Equal(new ExtractedLiteral("kept", "api_key", "settings.js", 2),
            Assert.Single(new SourcePreprocessor().Extract(JavaScript(source))));
    }

    [Fact]
    public void SendsOnlyTheEnvironmentDefaultToProviderClassification()
    {
        const string payload = "Aa01234567";
        string token = "sk_test_" + payload;
        var input = JavaScript($"""
            const key = process.env["{token}"];
            const fallback = process.env.API_KEY ?? "{token}";
            """);
        var detector = new SecretDetector(new SourcePreprocessor(), new ProviderClassifier());
        var finding = Assert.Single(detector.Detect(input));

        Assert.Equal("ProviderPattern", finding.DetectionMethod);
        Assert.Equal("Stripe", finding.Provider);
        Assert.Equal(2, finding.LineNumber);
    }
}
