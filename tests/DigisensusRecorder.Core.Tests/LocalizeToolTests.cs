using DigisensusRecorder.Localize;

namespace DigisensusRecorder.Core.Tests;

public class LocalizeToolTests
{
    private const string Catalog = """
        {
          "sourceLanguage" : "en",
          "strings" : {
            "Stop" : { "localizations" : {
              "lt" : { "stringUnit" : { "state" : "translated", "value" : "Stabdyti" } },
              "ja" : { "stringUnit" : { "state" : "new", "value" : "" } } } },
            "%lld calls" : { "localizations" : {
              "en" : { "variations" : { "plural" : {
                "one" : { "stringUnit" : { "state" : "translated", "value" : "%lld call" } },
                "other" : { "stringUnit" : { "state" : "translated", "value" : "%lld calls" } } } } },
              "lt" : { "variations" : { "plural" : {
                "other" : { "stringUnit" : { "state" : "translated", "value" : "%lld skambučių" } },
                "few" : { "stringUnit" : { "state" : "translated", "value" : "%lld skambučiai" } },
                "one" : { "stringUnit" : { "state" : "translated", "value" : "%lld skambutis" } } } } },
              "ja" : { "stringUnit" : { "state" : "translated", "value" : "%lld件の通話" } } } },
            "%@ of %@" : { "localizations" : {
              "en" : { "stringUnit" : { "state" : "new", "value" : "%1$@ of %2$@" } },
              "lt" : { "stringUnit" : { "state" : "translated", "value" : "%@ iš %@" } },
              "ja" : { "stringUnit" : { "state" : "translated", "value" : "%2$@中%1$@" } } } },
            "%lld of %lld" : { "localizations" : {
              "en" : { "stringUnit" : { "state" : "new", "value" : "%1$lld of %2$lld" } },
              "lt" : { "stringUnit" : { "state" : "translated", "value" : "%lld iš %lld" } },
              "ja" : { "stringUnit" : { "state" : "translated", "value" : "%2$lld件中%1$lld件" } } } },
            "%lld%% of {the} call" : { "localizations" : {
              "lt" : { "stringUnit" : { "state" : "translated", "value" : "%lld%% {viso} skambučio" } } } },
            "Not for translators" : { "shouldTranslate" : false }
          },
          "version" : "1.0"
        }
        """;

    [Theory]
    [InlineData("Stop", "Stop")]
    [InlineData("%@ call", "{0} call")]
    [InlineData("%lld calls", "{0} calls")]
    [InlineData("error %d", "error {0}")]
    [InlineData("%@ answered %lld. Check the server address.", "{0} answered {1}. Check the server address.")]
    [InlineData("%1$@ of %2$@", "{0} of {1}")]
    [InlineData("%2$@中%1$@", "{1}中{0}")]
    [InlineData("%2$lld件中%1$lld件", "{1}件中{0}件")]
    [InlineData("[Terms](%1$@) and [more](%2$@), again %1$@", "[Terms]({0}) and [more]({1}), again {0}")]
    [InlineData("%.1f s", "{0:F1} s")]
    [InlineData("%f", "{0:F6}")]
    [InlineData("%02d:%02d", "{0:D2}:{1:D2}")]
    [InlineData("%5d|%-8@|", "{0,5}|{1,-8}|")]
    [InlineData("%x and %04X", "{0:x} and {1:X4}")]
    [InlineData("%lld%% done", "{0}% done")]
    [InlineData("%@ in {braces}", "{0} in {{braces}}")]
    [InlineData("50% off, {as written}", "50% off, {as written}")]
    [InlineData("100%% literal", "100%% literal")]
    public void PrintfSpecifiersBecomeDotNetPlaceholders(string printf, string expected)
    {
        Assert.Equal(expected, PrintfFormat.ToDotNet(printf));
    }

    [Fact]
    public void ConvertedFormatsPrintLikeTheOriginals()
    {
        var invariant = System.Globalization.CultureInfo.InvariantCulture;
        Assert.Equal("7件中2件", string.Format(invariant, PrintfFormat.ToDotNet("%2$lld件中%1$lld件"), 2, 7));
        Assert.Equal("1.3 s", string.Format(invariant, PrintfFormat.ToDotNet("%.1f s"), 1.25001));
        Assert.Equal("03:07", string.Format(invariant, PrintfFormat.ToDotNet("%02d:%02d"), 3, 7));
        Assert.Equal("40% of {the} call", string.Format(invariant, PrintfFormat.ToDotNet("%lld%% of {the} call"), 40));
    }

    [Fact]
    public void ArgumentsKeepTheirPositionAndKind()
    {
        Assert.Empty(PrintfFormat.Arguments("50% off"));
        Assert.False(PrintfFormat.HasArguments("100%% literal"));
        Assert.Equal([new FormatArgument(0, ArgumentKind.Text), new FormatArgument(1, ArgumentKind.Integer)],
            PrintfFormat.Arguments("%@ answered %lld."));
        Assert.Equal([new FormatArgument(1, ArgumentKind.Integer), new FormatArgument(0, ArgumentKind.Text)],
            PrintfFormat.Arguments("%2$d of %1$@"));
        Assert.Equal([new FormatArgument(0, ArgumentKind.Decimal)], PrintfFormat.Arguments("%.2f"));
    }

    [Theory]
    [InlineData("%e")]
    [InlineData("%+d")]
    [InlineData("%@ is 50% of it")]
    [InlineData("%0$@")]
    [InlineData("%.2d")]
    public void SpecifiersThatCannotBeConvertedAreRefused(string printf)
    {
        Assert.Throws<FormatException>(() => PrintfFormat.ToDotNet(printf));
    }

    [Fact]
    public void CatalogBecomesOneResourcePerLanguage()
    {
        var resources = new LanguageResources(StringCatalog.Parse(Catalog), ["en", "ja", "lt"]);
        Assert.Empty(resources.Problems);
        Assert.Equal(["Stop", "{0} calls", "{0} of {1}", "{0}% of {{the}} call"], resources.Keys);
        Assert.Equal("""
            {
            "{0} calls": {"one": "{0} call", "other": "{0} calls"}
            }

            """.ReplaceLineEndings("\n"), resources.Json("en"));
        Assert.Equal("""
            {
            "Stop": "Stabdyti",
            "{0} calls": {"one": "{0} skambutis", "few": "{0} skambučiai", "other": "{0} skambučių"},
            "{0} of {1}": "{0} iš {1}",
            "{0}% of {{the}} call": "{0}% {{viso}} skambučio"
            }

            """.ReplaceLineEndings("\n"), resources.Json("lt"));
        Assert.Equal("""
            {
            "{0} calls": "{0}件の通話",
            "{0} of {1}": {"text text": "{1}中{0}", "integer integer": "{1}件中{0}件"}
            }

            """.ReplaceLineEndings("\n"), resources.Json("ja"));
    }

    [Fact]
    public void ResourcesAreWrittenAsOneFilePerLanguage()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"digisensus-recorder-strings-{Guid.NewGuid()}");
        try
        {
            new LanguageResources(StringCatalog.Parse(Catalog), ["en", "ja", "lt"]).Write(folder);
            Assert.Equal(["en.json", "ja.json", "lt.json"], Directory.EnumerateFiles(folder).Select(Path.GetFileName).Order(StringComparer.Ordinal));
            using var written = System.Text.Json.JsonDocument.Parse(File.ReadAllBytes(Path.Combine(folder, "lt.json")));
            Assert.Equal("Stabdyti", written.RootElement.GetProperty("Stop").GetString());
            Assert.Equal("{0} skambučiai", written.RootElement.GetProperty("{0} calls").GetProperty("few").GetString());
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void CatalogMistakesAreReportedInsteadOfWritten()
    {
        var unknownLanguage = new LanguageResources(StringCatalog.Parse(Catalog), ["en", "lt"]);
        Assert.Contains(unknownLanguage.Problems, problem => problem.Contains("\"ja\""));

        var wrongArgument = Catalog.Replace("%lld件の通話", "%@件の通話");
        Assert.Contains(new LanguageResources(StringCatalog.Parse(wrongArgument), ["en", "ja", "lt"]).Problems,
            problem => problem.StartsWith("ja:") && problem.Contains("%lld calls"));

        var extraArgument = Catalog.Replace("Stabdyti", "Stabdyti %@");
        Assert.Contains(new LanguageResources(StringCatalog.Parse(extraArgument), ["en", "ja", "lt"]).Problems,
            problem => problem.StartsWith("lt:") && problem.Contains("\"Stop\""));

        var sameKinds = Catalog.Replace("\"%lld of %lld\"", "\"%1$@ of %2$@\"");
        Assert.Contains(new LanguageResources(StringCatalog.Parse(sameKinds), ["en", "ja", "lt"]).Problems,
            problem => problem.Contains("\"{0} of {1}\"") && problem.Contains("cannot be told apart"));

        var deviceVariation = Catalog.Replace("\"plural\"", "\"device\"");
        Assert.Throws<FormatException>(() => StringCatalog.Parse(deviceVariation));
    }

    [Fact]
    public void StringsAreFoundInCSharp()
    {
        const string code = """"
            var a = L.T("Stop");
            var b = L.T("Delete “{0}”?", recording.Heading);
            var c = L.T("He said \"no\"\tand left\u0001", 1);
            var d = L.T("first " +
                "second", 2);
            var e = L.T(@"C:\path ""quoted""");
            var f = L.T(english);
            var g = L.T($"interpolated {a}");
            var h = HTML.T("not ours") + XL.T("nor this");
            """";
        var found = SourceStrings.InCSharp(code, "Sample.cs").ToList();
        Assert.Equal(["Stop", "Delete “{0}”?", "He said \"no\"\tand left\u0001", "first second", "C:\\path \"quoted\"", null, null],
            found.Select(use => use.Text));
        Assert.Equal("Sample.cs:4", found[3].Place);
        Assert.Equal(7, found[5].Line);
    }

    [Fact]
    public void StringsAreFoundInXaml()
    {
        const string markup = """
            <TextBlock Text="{app:T 'You'}" />
            <Button ToolTip="{app:T 'Transcription &amp; AI settings'}" Content="{app:T Stop}" />
            <TextBlock Text="{app:T 'Press Stop when you\'re done'}" />
            <app:TagBrush x:Key="TagBrush" />
            """;
        var found = SourceStrings.InXaml(markup, "Sample.xaml").ToList();
        Assert.Equal(["You", "Transcription & AI settings", "Stop", "Press Stop when you're done"], found.Select(use => use.Text));
        Assert.Equal("Sample.xaml:2", found[2].Place);
    }

    [Fact]
    public void ReportSeparatesMatchedCloseAndWindowsOnlyStrings()
    {
        SourceString[] used =
        [
            new("Stop", "A.cs", 1),
            new("Stop", "B.xaml", 7),
            new("{0} calls", "A.cs", 2),
            new("Press Stop or Ctrl+R when you're done", "A.cs", 3),
            new("Show in File Explorer", "A.cs", 4),
            new("Transcribing...", "A.cs", 5),
            new("No calls yet.", "A.cs", 6),
            new("Updated to {0} ({1})", "A.cs", 7),
            new("The request timed out.", "A.cs", 8),
            new(null, "Text.cs", 9),
        ];
        string[] catalog =
        [
            "Stop", "%lld calls", "Press Stop or ⌘R when you're done", "Show in Finder", "Transcribing…", "No calls yet",
            "Updated to %@", "Quit Digisensus Recorder",
        ];
        var report = new UsageReport(used, catalog.Select(LanguageResources.Key));
        Assert.Equal(8, report.Used);
        Assert.Equal(["Stop", "{0} calls"], report.Matched);
        Assert.Equal(
            [
                ("No calls yet.", "No calls yet"),
                ("Press Stop or Ctrl+R when you're done", "Press Stop or ⌘R when you're done"),
                ("Show in File Explorer", "Show in Finder"),
                ("Transcribing...", "Transcribing…"),
                ("Updated to {0} ({1})", "Updated to {0}"),
            ],
            report.NearMisses.Select(miss => (miss.Windows, miss.Mac)));
        Assert.Equal(["The request timed out."], report.WindowsOnly.Select(only => only.Text));
        Assert.Equal(6, report.MacOnly.Count);
        Assert.Equal("Text.cs:9", Assert.Single(report.Unreadable).Place);
        var text = report.Text();
        Assert.Contains("Windows: \"Show in File Explorer\"", text);
        Assert.Contains("\"The request timed out.\"    A.cs:8", text);
        Assert.Contains("\"Quit Digisensus Recorder\"", text);
    }
}
