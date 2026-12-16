using System.Reflection;
using GasCore.Registry;

// Usage: RegistryCheck <GasCore folder of a mod> [more folders]
// Each folder holds definitions/, reactions/ and patches/ (the layout a gas pack ships). The vanilla gas list is read from the installed GasCore runtime.
const string Workshop = @"D:\SteamLibrary\steamapps\workshop\content\544550\3763763583";
var runtime = Assembly.LoadFrom(Path.Combine(Workshop, "GasCore.Runtime.dll"));
string vanilla;
using (var s = runtime.GetManifestResourceStream("GasCore.Runtime.Assets.Definitions.Vanilla.gases.json"))
using (var r = new StreamReader(s)) vanilla = r.ReadToEnd();

var defs = new List<string>(); var reactions = new List<string>(); var patches = new List<string>();
foreach (var root in args)
{
    foreach (var (list, name) in new[] { (defs, "definitions"), (reactions, "reactions"), (patches, "patches") })
    {
        var d = Path.Combine(root, name);
        if (Directory.Exists(d)) list.Add(d);
    }
}
var result = GasRegistryLoader.LoadJsonAndDirectories(new[] { vanilla }, defs, reactions, patches, new Dictionary<string, string>(), new Dictionary<string, string>());
int errors = 0;
foreach (var d in result.Diagnostics)
{
    if (d.Severity == GasRegistryDiagnosticSeverity.Error) errors++;
    Console.WriteLine($"{d.Severity.ToString().ToUpperInvariant()} {d.Code} [{d.Subject}] {d.Message}");
}
Console.WriteLine(result.IsSuccess && errors == 0 ? $"REGISTRY OK ({result.Diagnostics.Count} notes)" : $"REGISTRY REJECTED ({errors} errors)");
return errors == 0 && result.IsSuccess ? 0 : 1;
