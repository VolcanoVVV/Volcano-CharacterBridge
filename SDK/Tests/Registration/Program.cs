using System.Runtime.Loader;
using Path = System.IO.Path;
using System.Text.Json;
using SPTarkov.Server.Core.Models.Common;
using SPTarkov.Server.Core.Models.Spt.Config;
using SPTarkov.Server.Core.Models.Eft.Profile;
using SPTarkov.Server.Core.Servers;
using SPTarkov.Server.Core.Models.Spt.Tables;
using SPTarkov.Server.Core.Models.Eft.Common.Tables;
using SPTarkov.Server.Core.Services.Server;
using SPTarkov.Server.Core.Loaders;
using SPTarkov.Server.Core.Utils;
using SPTarkov.Server.Core.Utils.Json;
using CharacterBridge.Server;
using Customization = SPTarkov.Server.Core.Models.Eft.Common.Tables.Customization;

string runtime = Path.GetFullPath(args[0]);
string test = Path.GetFullPath(args[1]);
if (!File.Exists(Path.Combine(test, ".cb-fixture")) ||
    Directory.Exists(Path.Combine(test, "SPT_Runtime/user/profiles")) ||
    File.Exists(Path.Combine(test, "SPT_Runtime/SPT.Server.exe")))
    throw new InvalidOperationException("A fresh isolated data fixture is required");

Directory.SetCurrentDirectory(Path.Combine(test, "SPT_Runtime"));
string mod = Path.GetFullPath("user/mods/CharacterBridge.Server");
AssemblyLoadContext.Default.Resolving += (context, name) =>
{
    string path = Path.Combine(name.Name == "CharacterBridge.Server" ? mod : runtime, name.Name + ".dll");
    return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
};
CheckRegistration.CheckVersions();
if (args.Length == 3 && args[2] == "--actions")
    await ActionRegistrationTests.Run(mod);
else
    await CheckRegistration.Run(runtime, mod, args[2..]);

static class CheckRegistration
{
    internal static void CheckVersions()
    {
        var range = new CharacterBridge.Server.Metadata().SptVersion;
        var runtime = typeof(BundleLoader).Assembly.GetName().Version!.ToString(3);
        foreach (string version in new[] { runtime, "5.0.0", "5.0.1", "5.0.27" })
            Check(range.IsSatisfied(version), $"Missing server patch {version}");
        foreach (string version in new[] { "4.1.7", "5.0.0-pre.1", "5.0.2-beta.1", "5.1.0", "6.0.0" })
            Check(!range.IsSatisfied(version), $"Unexpected server patch {version}");
        Console.WriteLine($"SPT SERVER RANGE PASS {range} | runtime {runtime}");
    }

    static void Check(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException(what);
    }

    internal static async Task Run(string runtime, string mod, string[] ids)
    {
        Check(Path.GetDirectoryName(typeof(Registration).Assembly.Location) == mod, "wrong mod directory");
        var json = new JsonUtil([new SptJsonConverterRegistrator()]);
        var hash = new HashUtil(null!);
        var cache = new BundleHashCacheService(json, hash, new FileUtil());
        var loader = new BundleLoader(null!, json, cache);
        string Input(string relative) => File.ReadAllText(Path.Combine(runtime, "SPT_Data", relative));
        var config = json.Deserialize<CoreConfig>(Input("configs/core.json"))!;
        var native = json.Deserialize<Dictionary<MongoId, CustomizationItem>>(Input("database/templates/customization.json"))!;
        var table = new TemplateTable
        {
            Customization = native, Character = [], CustomisationStorage = [], Items = [], Prestige = null!,
            MainQuestNotes = null!, MainQuests = null!, QuestChains = null!, VariableGroups = null!,
            QuestVariables = null!, SubtitleTracks = null!, Tapes = null!, Endings = null!, LeagueRanks = null!,
            Quests = [], RepeatableQuests = null!, Handbook = null!, Dialogue = null!, Profiles = [],
            Prices = [], DefaultEquipmentPresets = [], Achievements = [], CustomAchievements = [], LocationServices = null!
        };
        var locales = new LocaleTable
        {
            Global = new() { ["ch"] = new LazyLoad<GlobalLocaleDictionary>(() => new(), true),
                             ["en"] = new LazyLoad<GlobalLocaleDictionary>(() => new(), true) },
            Menu = [], Languages = []
        };
        const string ragman = "5ac3b934156ae10c4430e83c";
        var stock = json.Deserialize<List<Suit>>(Input($"database/traders/{ragman}/suits.json"))!;
        int stockCount = stock.Count;
        var oldStock = json.Serialize(stock);
        var rag = new Trader { Suits = stock, Base = null!, Assort = null!, Dialogue = [], QuestAssort = [] };
        var traders = new TradersTable { [ragman] = rag };
        var registration = new Registration(locales, table, traders, loader);
        int original = native.Count;
        await registration.OnLoadAsync(default);
        Check(rag.Suits.Count == stockCount + ids.Length * 2 && native.Count == original + ids.Length * 6, "record counts");
        Check(table.CustomisationStorage.Count == ids.Length * 3, "default appearances");
        Check(locales.Global.Values.All(t => t.Value?.Count == ids.Length * 18), "locale counts");

        // Check the payload the client receives, not only the server-side objects.
        // Native suits can intentionally require a different trader.
        string Offers()
        {
            Check(json.Serialize(rag.Suits.Take(stockCount).ToList()) == oldStock, "native suits changed");
            var wire = json.Serialize(rag.Suits.Skip(stockCount).ToList())!;
            using var offers = JsonDocument.Parse(wire);
            var rows = offers.RootElement.EnumerateArray().ToArray();
            Check(rows.Length == ids.Length * 2, "outfit offer count");
            foreach (string role in ids)
            {
                var file = Path.Combine(mod, "Roles", role, "db", "CustomClothing", role.ToLowerInvariant() + ".json");
                using var clothes = JsonDocument.Parse(File.ReadAllBytes(file));
                foreach (var part in clothes.RootElement.EnumerateArray())
                {
                    string Text(string key) => part.GetProperty(key).GetString()!;
                    var row = rows.Single(x => x.GetProperty("_id").GetString() == Text("outfitId"));
                    string label = role + "/" + Text("type");
                    Check(row.GetProperty("suiteId").GetString() == Text("suiteId") &&
                          row.GetProperty("tid").GetString() == Text("traderId"), label + " identity");
                    var req = row.GetProperty("requirements");
                    Check(req.TryGetProperty("requiredTid", out var tid) && tid.GetString() == Text("traderId") &&
                          tid.GetString() == ragman, label + " invalid requiredTid: " + req.GetRawText());
                    foreach (string key in new[]{"loyaltyLevel", "profileLevel", "standing"})
                        Check(req.GetProperty(key).GetDouble() == part.GetProperty(key).GetDouble(), label + " " + key);
                    foreach (string key in new[]{"skillRequirements", "questRequirements", "achievementRequirements"})
                        Check(req.GetProperty(key).ValueKind == JsonValueKind.Array, label + " " + key);
                    var payment = req.GetProperty("itemRequirements").EnumerateArray().Single();
                    Check(payment.GetProperty("type").GetString() == "ItemRequirement" &&
                          payment.GetProperty("_tpl").GetString() == Text("currencyId") &&
                          payment.GetProperty("count").GetDouble() == part.GetProperty("price").GetDouble(), label + " payment");
                }
            }
            return wire;
        }
        var initialOffers = Offers();
        Console.WriteLine($"PASS {stockCount} native suits unchanged, {ids.Length * 2} serialized custom offers with valid trader and payment");
        int expected = 0;
        foreach (var id in ids)
        {
            string role = Path.Combine(mod, "Roles", id);
            using var file = JsonDocument.Parse(File.ReadAllBytes(Path.Combine(role, "bundles.json")));
            foreach (var row in file.RootElement.GetProperty("manifest").EnumerateArray())
            {
                var key = row.GetProperty("key").GetString()!;
                var info = loader.GetBundle(key) ?? throw new Exception("unregistered " + key);
                string path = Path.Combine(role, "bundles", key);
                Check(info.FileName == key && info.Size == new FileInfo(path).Length, "file " + key);
                Check(info.Crc == await hash.GenerateCrc32ForFileAsync(path, default), "CRC " + key);
                Check(info.Dependencies.SequenceEqual(row.GetProperty("dependencyKeys").EnumerateArray()
                    .Select(x => x.GetString()!)), "dependencies " + key);
                expected++;
            }
        }
        var bundles = loader.GetBundles();
        Check(bundles.Count == expected, "unexpected manifest entry");
        Console.WriteLine("Testing duplicate registration, expect one CB701 rejection per role");
        int records = table.Customization.Count;
        await registration.OnLoadAsync(default);
        Check(table.Customization.Count == records && rag.Suits.Count == stockCount + ids.Length * 2 &&
            loader.GetBundles().Count == expected, "duplicate registration changed state");
        Check(initialOffers == Offers(), "duplicate registration changed purchase requirements");
        Console.WriteLine("PASS duplicate registration rejected without changes");
        var callbacks = new SPTarkov.Server.Core.Callbacks.BundleCallbacks(new HttpResponseUtil(json, null!), loader);
        File.WriteAllText("../manifest.json", await callbacks.GetBundles("/singleplayer/bundles", null!, default));
        Console.WriteLine($"PASS {expected} SPT bundles with CRC, size and dependencies");
        await VerifyWorkshop(json, config, table, traders, ids);
    }

    static async Task VerifyWorkshop(JsonUtil json, CoreConfig config, TemplateTable table, TradersTable traders, string[] ids)
    {
        Directory.CreateDirectory("user/profiles");
        var saves = new SaveServer(new FileUtil(), [], json, new HashUtil(null!), null!, null!, null!, config);
        MongoId session = "222222222222222222222222";
        const string profile = "333333333333333333333333";
        saves.CreateProfile(new SPTarkov.Server.Core.Models.Eft.Profile.Info { ProfileId = session });
        var pmc = saves.GetProfile(session)!.CharacterData!.PmcData!;
        pmc.Id = profile;
        pmc.Info = new() { Side = "Usec" };
        pmc.Customization = new Customization();
        var router = new WorkshopRouter(json, saves, table);
        async Task<string> Send(string action, string value, string pid = profile)
        {
            var request = JsonSerializer.Serialize(new { Action = action, Profile = pid, Value = value });
            return (string)await router.HandleStaticAsync("/characterbridge/v1/workshop", request, session, "");
        }

        var helper = new SPTarkov.Server.Core.Helpers.Profile.ProfileHelper(
            null!, table, null!, null!, saves, null!, null!, null!, null!);
        var controller = new SPTarkov.Server.Core.Controllers.CustomizationController(
            null!, table, null!, traders, null!, saves, null!, helper, null!, null!);
        var clothing = new SPTarkov.Server.Core.Callbacks.CustomizationCallbacks(
            controller, saves, new HttpResponseUtil(json, null!));
        const string ragman = "5ac3b934156ae10c4430e83c";
        foreach (string side in new[] { "Usec", "Bear" })
        {
            pmc.Info.Side = side;
            string? previous = null;
            string url = $"/client/trading/customization/{ragman}/{side.ToLowerInvariant()}/offers";
            var expected = ids.SelectMany(id => new[]{1, 5}.Select(slot =>
                table.Customization.Values.Single(x => x.Name == $"CB_{id}_{slot}")))
                .Where(x => x.Properties!.Side!.Contains(side)).ToArray();
            for (int visit = 0; visit < 10; visit++)
            {
                string response = await clothing.GetTraderSuits(url, null!, session);
                using var payload = JsonDocument.Parse(response);
                var offers = payload.RootElement.GetProperty("data").EnumerateArray().ToArray();
                Check(previous == null || previous == response, side + " unstable clothing response");
                previous = response;
                foreach (var suit in expected)
                {
                    var offer = offers.Single(x => x.GetProperty("suiteId").GetString() == suit.Id.ToString());
                    Check(offer.GetProperty("requirements").GetProperty("requiredTid").GetString() == ragman,
                          side + " missing requiredTid for " + suit.Name);
                }
            }
            Console.WriteLine($"PASS {side} 10 SPT GetTraderSuits responses stable, {expected.Length} custom offers exactly once");
            using var list = JsonDocument.Parse(await Send("list", ""));
            string voice = list.RootElement.GetProperty("voices")[0].GetProperty("id").GetString()!;
            Check(await Send("voice", voice, "wrong") == "PROFILE", "wrong profile");
            Check(await Send("voice", "missing") == "REJECT" && await Send("outfit", "unknown") == "REJECT", "bad selection");
            Check(await Send("voice", voice) == "OK", "save voice");
            foreach (string id in ids)
            {
                Check(await Send("outfit", id) == "OK", "save outfit " + id);
                string prefix = table.Customization.Values.Single(x => x.Name == "CB_" + id + "_0").Id.ToString()[..23];
                var disk = json.Deserialize<SptProfile>(File.ReadAllText($"user/profiles/{session}.json"))!;
                var c = disk.CharacterData!.PmcData!.Customization!;
                Check(c.Voice == voice && c.Head == prefix + "0" && c.Body == prefix + "3" &&
                    c.Hands == prefix + "4" && c.Feet == prefix + "7", "saved outfit or voice " + id);
            }
            Console.WriteLine($"PASS {side} workshop routes, selection rejection, outfit and voice disk readback");
        }
    }
}
