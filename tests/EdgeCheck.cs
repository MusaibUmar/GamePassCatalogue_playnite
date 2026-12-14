using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Remoting.Messaging;
using System.Runtime.Remoting.Proxies;
using System.Runtime.Serialization;
using Newtonsoft.Json;
using GamePassCatalogue;

// 1. Countries without cloud, and PC-Game-Pass-only countries: what the settings offer and what gets imported.
// 2. API down: with a saved copy (used, marked stale) and without one (clear error, no crash).
// 3. Details as a monthly base plus what's new since, merged; games.json when the API doesn't have them.
static class EdgeCheck
{
    static int failures;
    static void Expect(bool ok, string what) { Console.WriteLine((ok ? "  ok   " : "  FAIL ") + what); if (!ok) failures++; }

    static void Main(string[] a)
    {
        AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
        {
            var p = Path.Combine(Environment.GetEnvironmentVariable("LOCALAPPDATA"), "Playnite", new AssemblyName(e.Name).Name + ".dll");
            return File.Exists(p) ? Assembly.LoadFrom(p) : null;
        };
        FakePlayniteJson.Install();
        Countries(a[0]);
        ApiDown(a[0]);
        BaseAndNew(a[0]);
        Console.WriteLine(failures == 0 ? "ALL PASSED" : failures + " FAILED");
        Environment.Exit(failures);
    }

    static GamePassSettingsViewModel Vm(Rules.Offer offer, GamePassSettings s)
    {
        var vm = (GamePassSettingsViewModel)FormatterServices.GetUninitializedObject(typeof(GamePassSettingsViewModel));
        var t = typeof(GamePassSettingsViewModel);
        t.GetField("offer", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(vm, offer);
        t.GetField("plans", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(vm, Rules.Plans);
        t.GetField("platformMessage", BindingFlags.NonPublic | BindingFlags.Instance).SetValue(vm, "");
        vm.Settings = s;
        return vm;
    }

    static void Countries(string exp)
    {
        var details = JsonConvert.DeserializeObject<Dictionary<string, GameDetails>>(File.ReadAllText(Path.Combine(exp, "games.json")));
        var included = typeof(GamePassLibrary).GetMethod("Included", BindingFlags.NonPublic | BindingFlags.Instance);
        int Count(GamePassSettings s, MarketFile m, Rules.Offer o)
        {
            var lib = (GamePassLibrary)FormatterServices.GetUninitializedObject(typeof(GamePassLibrary));
            lib.settings = Vm(o, s);
            return m.games.Count(g => (bool)included.Invoke(lib, new object[] { g, details.TryGetValue(g.id, out var d) ? d : null, o }));
        }
        MarketFile Load(string cc) => JsonConvert.DeserializeObject<MarketFile>(File.ReadAllText(Path.Combine(exp, cc + ".json")));

        Console.WriteLine("Greece (no cloud):");
        var gr = Load("GR"); var go = Rules.Offer.From(gr);
        var vm = Vm(go, new GamePassSettings { Country = "GR", Plan = "ultimate" });
        Expect(go.Plans.Count == 4, "all 4 plans offered: " + string.Join(", ", go.Plans));
        Expect(!vm.CloudOffered && vm.CloudLabel.Contains("not offered in Greece"), "cloud greyed out: \"" + vm.CloudLabel + "\"");
        Expect(!vm.PlayModes.Any(p => p.Key == "cloud"), "no \"stream in browser\" Play choice: " + string.Join(" / ", vm.PlayModes.Select(p => p.Key)));
        Expect(vm.PlanNote.Contains("Cloud play isn't offered in Greece"), "plan note says so");
        var onlyCloud = new GamePassSettings { Country = "GR", Console = false, PC = false, Cloud = true };
        Vm(go, onlyCloud);
        Expect(onlyCloud.PC, "only Cloud ticked: settings switch PC back on (never left with no usable platform)");
        Expect(Count(new GamePassSettings { Country = "GR" }, gr, go) > 0, "defaults import " + Count(new GamePassSettings { Country = "GR" }, gr, go) + " games");

        Console.WriteLine("Albania (PC Game Pass only):");
        var al = Load("AL"); var ao = Rules.Offer.From(al);
        var avm = Vm(ao, new GamePassSettings { Country = "AL", Plan = "ultimate" });
        Expect(ao.Plans.SetEquals(new[] { "pcgp" }), "only PC Game Pass offered: " + string.Join(", ", ao.Plans));
        Expect(!avm.VerifySettings(out var e2) && e2.Any(x => x.Contains("isn't sold in Albania")), "saving Ultimate is refused: " + string.Join(" ", e2));
        var pc = new GamePassSettings { Country = "AL", Plan = "pcgp" };
        var pvm = Vm(ao, pc);
        Expect(pvm.VerifySettings(out var e3), "PC Game Pass saves fine " + string.Join(" ", e3));
        Expect(!pvm.ConsoleOffered && !pvm.CloudOffered, "console and cloud greyed out");
        Expect(pvm.PlanNote.Contains("Not sold in Albania: Essential, Premium, Ultimate"), "note: \"" + pvm.PlanNote.Replace("\n", " | ") + "\"");
        Expect(Count(pc, al, ao) > 0, "imports " + Count(pc, al, ao) + " PC games");
    }

    static void ApiDown(string exp)
    {
        var dir = Path.Combine(Path.GetTempPath(), "gp_apidown_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var down = new GamePassSettings { Country = "GR", ApiUrl = "https://127.0.0.1:9/" };  // nothing listens there
        var api = new ApiClient(dir, new Version(0, 3));

        Console.WriteLine("API down, first install (no saved copy):");
        var r1 = api.Load(down);
        Expect(r1.Market == null && !string.IsNullOrEmpty(r1.Error), "no data, error: " + r1.Error);

        Console.WriteLine("API down, with a saved copy older than the check interval:");
        File.Copy(Path.Combine(exp, "GR.json"), Path.Combine(dir, "gamepass_GR.json"));
        File.Copy(Path.Combine(exp, "games.json"), Path.Combine(dir, "gamepass_games.json"));
        foreach (var f in Directory.GetFiles(dir)) File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddDays(-3));
        var r2 = api.Load(down);
        Expect(r2.Market?.games?.Count > 0 && r2.Details.Count > 0 && r2.FromStaleCache, $"saved copy used ({r2.Market?.games?.Count} games), marked stale; error: {r2.Error}");

        Console.WriteLine("API up again:");
        var r3 = api.Load(new GamePassSettings { Country = "GR" });
        Expect(r3.Market?.games?.Count > 0 && !r3.FromStaleCache && r3.Error == null, $"fresh copy downloaded ({r3.Market?.games?.Count} games); error: {r3.Error}");
        Expect(File.Exists(Path.Combine(dir, "gamepass_details_base.json.etag")) || File.Exists(Path.Combine(dir, "gamepass_games.json.etag")), "ETag saved for cheap re-checks");
        Directory.Delete(dir, true);
    }

    static void BaseAndNew(string exp)
    {
        var dir = Path.Combine(Path.GetTempPath(), "gp_basenew_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        var down = new GamePassSettings { Country = "US", ApiUrl = "https://127.0.0.1:9/" };
        File.Copy(Path.Combine(exp, "US.json"), Path.Combine(dir, "gamepass_US.json"));
        File.Copy(Path.Combine(exp, "details_base.json"), Path.Combine(dir, "gamepass_details_base.json"));
        var some = JsonConvert.DeserializeObject<Dictionary<string, GameDetails>>(File.ReadAllText(Path.Combine(exp, "details_base.json"))).Keys.First();
        File.WriteAllText(Path.Combine(dir, "gamepass_details_new.json"), "{\"" + some + "\":{\"title\":\"Changed\"},\"9NEWGAME0001\":{\"title\":\"New\"}}");
        foreach (var f in Directory.GetFiles(dir)) File.SetLastWriteTimeUtc(f, DateTime.UtcNow);

        Console.WriteLine("Details from a saved base and new (no request needed):");
        var r = new ApiClient(dir, new Version(0, 5)).Load(down);
        Expect(r.Error == null && r.Details.Count > 900, $"base loaded ({r.Details.Count} games); error: {r.Error}");
        Expect(r.Details[some].title == "Changed" && r.Details["9NEWGAME0001"].title == "New", "new replaces and adds to the base");
        Expect(r.Market.games.All(g => g.coming || r.Details.ContainsKey(g.id)), "every playable US game has details");

        Console.WriteLine("Live API (base/new, or games.json from an older Worker):");
        var live = Path.Combine(dir, "live");
        var r2 = new ApiClient(live, new Version(0, 5)).Load(new GamePassSettings { Country = "US" });
        var used = File.Exists(Path.Combine(live, "gamepass_details_base.json")) ? "base/new" : "games.json";
        Expect(r2.Error == null && r2.Details.Count > 900, $"details loaded from {used} ({r2.Details.Count} games); error: {r2.Error}");
        Directory.Delete(dir, true);
    }
}

// Playnite gives plugins its JSON reader at runtime; outside Playnite this stands in for it, using the same library.
class FakePlayniteJson : RealProxy
{
    FakePlayniteJson() : base(typeof(Playnite.SDK.Data.IDataSerializer)) { }

    public static void Install() =>
        typeof(Playnite.SDK.Data.Serialization).GetField("serializer", BindingFlags.NonPublic | BindingFlags.Static)
            .SetValue(null, new FakePlayniteJson().GetTransparentProxy());

    public override IMessage Invoke(IMessage msg)
    {
        var call = (IMethodCallMessage)msg;
        var m = (MethodInfo)call.MethodBase;
        object result;
        if (m.Name == "FromJson") result = JsonConvert.DeserializeObject((string)call.Args[0], m.ReturnType);
        else if (m.Name == "FromJsonFile") result = JsonConvert.DeserializeObject(File.ReadAllText((string)call.Args[0]), m.ReturnType);
        else if (m.Name == "GetClone") result = JsonConvert.DeserializeObject(JsonConvert.SerializeObject(call.Args[0]), m.ReturnType);
        else if (m.Name == "ToJson") result = JsonConvert.SerializeObject(call.Args[0]);
        else throw new NotSupportedException(m.Name);
        return new ReturnMessage(result, null, 0, call.LogicalCallContext, call);
    }
}
