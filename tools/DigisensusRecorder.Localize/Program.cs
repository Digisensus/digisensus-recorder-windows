using DigisensusRecorder.Core;
using DigisensusRecorder.Localize;

const string resources = "src/DigisensusRecorder.Core/Language/Strings";
const string sources = "src";

return args switch
{
    ["convert", var catalog] => Convert(catalog, resources),
    ["convert", var catalog, var folder] => Convert(catalog, folder),
    ["report", var catalog, var report] => Report(catalog, report, sources),
    ["report", var catalog, var report, var folder] => Report(catalog, report, folder),
    _ => Usage(),
};

static int Usage()
{
    Console.Error.WriteLine("localize convert <Localizable.xcstrings> [resource folder]");
    Console.Error.WriteLine("    writes one <language>.json per language of the app, by default into " + resources);
    Console.Error.WriteLine("localize report <Localizable.xcstrings> <report file> [source folder]");
    Console.Error.WriteLine("    lists the strings of the Windows code that the catalog lacks, and the catalog strings Windows does not use");
    return 2;
}

static int Convert(string catalogPath, string folder)
{
    var catalog = StringCatalog.Read(catalogPath);
    var converted = new LanguageResources(catalog, AppLanguage.Codes);
    if (converted.Problems.Count > 0)
    {
        foreach (var problem in converted.Problems) Console.Error.WriteLine(problem);
        return 1;
    }
    converted.Write(folder);
    foreach (var code in converted.Codes)
    {
        var entries = converted.For(code);
        var missing = code == catalog.SourceLanguage ? 0 : converted.Keys.Count - entries.Count;
        Console.WriteLine($"{code}: {entries.Count} strings" + (missing > 0 ? $", {missing} not translated" : ""));
    }
    Console.WriteLine($"{converted.Keys.Count} catalog strings written to {folder}");
    return 0;
}

static int Report(string catalog, string report, string folder)
{
    var keys = StringCatalog.Read(catalog).Strings.Keys.Select(LanguageResources.Key);
    var usage = new UsageReport(SourceStrings.InFolder(folder), keys);
    File.WriteAllText(report, usage.Text());
    Console.WriteLine(usage.Summary);
    return 0;
}
