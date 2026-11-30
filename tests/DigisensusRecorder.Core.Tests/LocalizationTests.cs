using System.Text.RegularExpressions;

namespace DigisensusRecorder.Core.Tests;

public partial class LocalizationTests
{
    private static readonly string[] Translated = [.. AppLanguage.Codes.Where(code => code != Translations.English)];

    [GeneratedRegex(@"\{([0-9]+)[^{}]*\}")]
    private static partial Regex Placeholder();

    private static string[] Placeholders(string text) =>
        [.. Placeholder().Matches(text.Replace("{{", "").Replace("}}", "")).Select(match => match.Groups[1].Value).Order(StringComparer.Ordinal)];

    public static TheoryData<string> Languages => [.. AppLanguage.Codes];

    [Theory]
    [MemberData(nameof(Languages))]
    public void EveryLanguageLoadsItsStrings(string code)
    {
        var strings = Translations.For(code);
        Assert.Equal(code, strings.Code);
        Assert.NotEmpty(strings.Entries);
        Assert.All(strings.Entries, entry => Assert.All(entry.Value.Texts, text => Assert.NotEqual("", text)));
    }

    [Fact]
    public void EveryStringIsTranslatedIntoEveryLanguage()
    {
        var keys = Translated.SelectMany(code => Translations.For(code).Entries.Keys).ToHashSet(StringComparer.Ordinal);
        Assert.True(keys.Count > 500);
        var missing = new List<string>();
        var mismatched = new List<string>();
        foreach (var code in Translated)
        {
            var entries = Translations.For(code).Entries;
            missing.AddRange(keys.Where(key => !entries.ContainsKey(key)).Select(key => $"{code}: {key}"));
            foreach (var (key, translation) in entries)
            {
                mismatched.AddRange(translation.Texts.Where(text => !Placeholders(text).SequenceEqual(Placeholders(key)))
                    .Select(text => $"{code}: {key} → {text}"));
            }
        }
        Assert.True(missing.Count == 0, $"{missing.Count} missing, e.g. {string.Join("; ", missing.Take(5))}");
        Assert.True(mismatched.Count == 0, string.Join("; ", mismatched.Take(5)));
    }

    [Fact]
    public void EveryStringInTheCodeIsTranslatedIntoEveryLanguage()
    {
        var folder = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(folder, "DigisensusRecorder.slnx"))) folder = Path.GetDirectoryName(folder)!;
        var used = Localize.SourceStrings.InFolder(Path.Combine(folder, "src")).Select(use => use.Text).OfType<string>()
            .ToHashSet(StringComparer.Ordinal);
        Assert.True(used.Count > 500);
        var missing = Translated.SelectMany(code => used.Where(text => !Translations.For(code).Entries.ContainsKey(text))
            .Select(text => $"{code}: {text}")).ToList();
        Assert.True(missing.Count == 0, $"{missing.Count} missing, e.g. {string.Join("; ", missing.Take(5))}");
    }

    [Fact]
    public void EnglishOnlyHoldsWhatDiffersFromTheSourceText()
    {
        var english = Translations.For("en");
        Assert.All(english.Entries, entry => Assert.True(entry.Value.IsPlural));
        Assert.Contains("{0} calls", english.Entries.Keys);
        Assert.All(english.Entries.Keys, key => Assert.Contains(key, Translations.For("lt").Entries.Keys));
    }

    [Fact]
    public void TextIsLookedUpInTheLanguage()
    {
        Assert.Equal("Stop", Translations.For("en").Text("Stop"));
        Assert.NotEqual("Stop", Translations.For("lt").Text("Stop"));
        Assert.Equal(Translations.For("de").Entries["No calls yet"].Other, Translations.For("de").Text("No calls yet"));
        Assert.Equal("Updated to 1.5.0", Translations.For("en").Format("Updated to {0}", ["1.5.0"]));
        Assert.Contains("1.5.0", Translations.For("lt").Format("Updated to {0}", ["1.5.0"]));
        Assert.NotEqual("Updated to 1.5.0", Translations.For("lt").Format("Updated to {0}", ["1.5.0"]));
    }

    [Fact]
    public void MissingTranslationsFallBackToEnglish()
    {
        var lithuanian = Translations.For("lt");
        Assert.Equal("Only on Windows", lithuanian.Text("Only on Windows"));
        Assert.Equal("Only on Windows: 3 of x", lithuanian.Format("Only on Windows: {0} of {1}", [3, "x"]));
        Assert.Equal("{braces} stay", lithuanian.Text("{braces} stay"));

        var finnish = Translations.For("fi");
        Assert.Empty(finnish.Entries);
        Assert.Equal("Stop", finnish.Text("Stop"));
        Assert.Equal("1 call", finnish.Format("{0} calls", [1]));
        Assert.Equal("4 calls", finnish.Format("{0} calls", [4]));
    }

    [Fact]
    public void PluralFormFollowsTheFirstNumber()
    {
        Assert.Equal("1 call", Translations.For("en").Format("{0} calls", [1]));
        Assert.Equal("0 calls", Translations.For("en").Format("{0} calls", [0]));
        Assert.Equal("12 calls", Translations.For("en").Format("{0} calls", [12L]));
        Assert.Equal("{0} calls", Translations.For("en").Text("{0} calls"));
        Assert.Equal("Added 1 task to Reminders.", Translations.For("en").Format("Added {0} tasks to Reminders.", [1]));

        Assert.Equal("1 skambutis", Translations.For("lt").Format("{0} calls", [1]));
        Assert.Equal("21 skambutis", Translations.For("lt").Format("{0} calls", [21]));
        Assert.Equal("3 skambučiai", Translations.For("lt").Format("{0} calls", [3]));
        Assert.Equal("10 skambučių", Translations.For("lt").Format("{0} calls", [10]));
        Assert.Equal("11 skambučių", Translations.For("lt").Format("{0} calls", [11]));
        Assert.Equal("1.5 skambučio", Translations.For("lt").Format("{0} calls", [1.5]));

        Assert.Equal("3件の通話", Translations.For("ja").Format("{0} calls", [3]));
        Assert.Equal("2 مكالمتان", Translations.For("ar").Format("{0} calls", [2]));
        Assert.Equal("5 مكالمات", Translations.For("ar").Format("{0} calls", [5]));

        var polish = Translations.For("pl");
        Assert.Equal(polish.Entries["{0} calls"].For(PluralCategory.Few).Replace("{0}", "22"), polish.Format("{0} calls", [22]));
        Assert.Equal(polish.Entries["{0} calls"].For(PluralCategory.Many).Replace("{0}", "25"), polish.Format("{0} calls", [25]));
        Assert.NotEqual(polish.Format("{0} calls", [22]).Replace("22", ""), polish.Format("{0} calls", [25]).Replace("25", ""));
    }

    [Theory]
    [InlineData("en", new[] { 1 }, new int[0], new int[0], new int[0], new int[0], new[] { 0, 2, 11, 21, 100 })]
    [InlineData("de", new[] { 1 }, new int[0], new int[0], new int[0], new int[0], new[] { 0, 2, 21 })]
    [InlineData("ja", new int[0], new int[0], new int[0], new int[0], new int[0], new[] { 0, 1, 2, 5, 100 })]
    [InlineData("zh-Hans", new int[0], new int[0], new int[0], new int[0], new int[0], new[] { 0, 1, 2 })]
    [InlineData("tr", new[] { 1 }, new int[0], new int[0], new int[0], new int[0], new[] { 0, 2, 21 })]
    [InlineData("fr", new[] { 0, 1 }, new int[0], new int[0], new int[0], new[] { 1000000, 3000000 }, new[] { 2, 17, 1000001 })]
    [InlineData("pt-BR", new[] { 0, 1 }, new int[0], new int[0], new int[0], new[] { 2000000 }, new[] { 2, 100 })]
    [InlineData("es", new[] { 1 }, new int[0], new int[0], new int[0], new[] { 1000000 }, new[] { 0, 2, 100 })]
    [InlineData("it", new[] { 1 }, new int[0], new int[0], new int[0], new[] { 1000000 }, new[] { 0, 2, 100 })]
    [InlineData("hi", new[] { 0, 1 }, new int[0], new int[0], new int[0], new int[0], new[] { 2, 10 })]
    [InlineData("he", new[] { 1 }, new int[0], new[] { 2 }, new int[0], new int[0], new[] { 0, 3, 10, 20, 100 })]
    [InlineData("lt", new[] { 1, 21, 31, 101 }, new int[0], new int[0], new[] { 2, 9, 22, 29, 102 }, new int[0], new[] { 0, 10, 11, 12, 19, 20, 30, 111, 112 })]
    [InlineData("pl", new[] { 1 }, new int[0], new int[0], new[] { 2, 3, 4, 22, 24, 102 }, new[] { 0, 5, 11, 12, 13, 14, 21, 25, 100, 112 }, new int[0])]
    [InlineData("ru", new[] { 1, 21, 101 }, new int[0], new int[0], new[] { 2, 4, 22, 104 }, new[] { 0, 5, 11, 12, 14, 20, 100, 111 }, new int[0])]
    [InlineData("uk", new[] { 1, 31 }, new int[0], new int[0], new[] { 3, 23 }, new[] { 0, 7, 13, 40 }, new int[0])]
    [InlineData("cs", new[] { 1 }, new int[0], new int[0], new[] { 2, 3, 4 }, new int[0], new[] { 0, 5, 11, 21, 22 })]
    [InlineData("ar", new[] { 1 }, new[] { 0 }, new[] { 2 }, new[] { 3, 10, 103, 110 }, new[] { 11, 26, 99, 111, 199 }, new[] { 100, 101, 102, 200, 1000 })]
    public void WholeNumbersTakeThePluralFormOfTheLanguage(string code, int[] one, int[] zero, int[] two, int[] few, int[] many, int[] other)
    {
        var language = Translations.For(code);
        Assert.All(zero, number => Assert.Equal(PluralCategory.Zero, language.Category(number)));
        Assert.All(one, number => Assert.Equal(PluralCategory.One, language.Category(number)));
        Assert.All(two, number => Assert.Equal(PluralCategory.Two, language.Category(number)));
        Assert.All(few, number => Assert.Equal(PluralCategory.Few, language.Category(number)));
        Assert.All(many, number => Assert.Equal(PluralCategory.Many, language.Category(number)));
        Assert.All(other, number => Assert.Equal(PluralCategory.Other, language.Category(number)));
    }

    [Fact]
    public void FractionsAndOtherArgumentsTakeTheirOwnPluralForm()
    {
        Assert.Equal(PluralCategory.Other, Translations.For("en").Category(1.5));
        Assert.Equal(PluralCategory.One, Translations.For("en").Category(1.0));
        Assert.Equal(PluralCategory.Other, Translations.For("en").Category(1.0m));
        Assert.Equal(PluralCategory.One, Translations.For("en").Category(-1));
        Assert.Equal(PluralCategory.Many, Translations.For("lt").Category(2.5));
        Assert.Equal(PluralCategory.Many, Translations.For("cs").Category(1.5));
        Assert.Equal(PluralCategory.Other, Translations.For("pl").Category(1.5));
        Assert.Equal(PluralCategory.Other, Translations.For("ru").Category(1.5));
        Assert.Equal(PluralCategory.One, Translations.For("fr").Category(1.5));
        Assert.Equal(PluralCategory.One, Translations.For("da").Category(0.5));
        Assert.Equal(PluralCategory.Other, Translations.For("ar").Category(3.5));
        Assert.Equal(PluralCategory.Other, Translations.For("lt").Category("21"));
        Assert.Equal(PluralCategory.Other, Translations.For("lt").Category(null));
        Assert.Equal(PluralCategory.Other, Translations.For("en").Category(double.NaN));
        Assert.Equal(PluralCategory.Other, Translations.For("en").Category(1e30));
        Assert.Equal(PluralCategory.Other, Translations.For("en").Category(ulong.MaxValue));
    }

    [Fact]
    public void ArgumentsGoWhereTheTranslationPutsThem()
    {
        Assert.Equal("7件中2件", Translations.For("ja").Format("{0} of {1}", [2, 7]));
        Assert.Equal("3:20中1:05", Translations.For("ja").Format("{0} of {1}", ["1:05", "3:20"]));
        Assert.Equal("2 of 7", Translations.For("en").Format("{0} of {1}", [2, 7]));
        Assert.Equal("2 iš 7", Translations.For("lt").Format("{0} of {1}", [2, 7]));
        Assert.Equal("2 iš 7", Translations.For("lt").Format("{0} of {1}", ["2", "7"]));
        var hindi = Translations.For("hi").Format("{0} of {1}", ["first", "second"]);
        Assert.True(hindi.IndexOf("second", StringComparison.Ordinal) < hindi.IndexOf("first", StringComparison.Ordinal));
    }

    [Fact]
    public void LanguagesLoadOnceFromAnyThread()
    {
        var codes = Enumerable.Repeat(AppLanguage.Codes, 8).SelectMany(all => all).ToArray();
        var loaded = new Translations[codes.Length];
        Parallel.For(0, codes.Length, index =>
        {
            loaded[index] = Translations.For(codes[index]);
            Assert.NotEqual("", loaded[index].Format("{0} calls", [index]));
        });
        Assert.All(Enumerable.Range(0, codes.Length), index => Assert.Same(Translations.For(codes[index]), loaded[index]));
    }
}
