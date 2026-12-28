using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using static RimScan.Tests.Program;

namespace RimScan.Tests;

internal static class RulesTests
{
    /// <summary>
    /// The rules of each version. Players only get their mods checked again if the version is a new one, so changed rules need a new line here.
    /// Never change a line of a version that was published.
    /// </summary>
    private static readonly Dictionary<int, string> versions = new()
    {
        [4] = "30b2fef4eea551c73585dd2594484aade8393f11d43fe8f77bea9cefd1c10335",
    };

    public static void Run()
    {
        Test("changed rules have a new version", () =>
        {
            JsonObject json = JsonNode.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "rules.json")))!.AsObject();
            int version = (int)json["rulesetVersion"]!;
            json.Remove("rulesetVersion");
            string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(json.ToJsonString()))).ToLowerInvariant();
            return version == versions.Keys.Max() && versions[version] == hash ? true
                : throw new InvalidDataException($"raise rulesetVersion in rules.json, and add a line to RulesTests.cs with the hash {hash}");
        });

        Test("the rules that are shipped have no mistakes", () => Shipped().Capabilities.Count > 0);

        const string run = @"{ ""id"": ""run"", ""tier"": ""suspicious"", ""title"": ""Runs"", ""match"": { ""members"": [""A::B""] } }";
        Test("good rules are read", () => RuleSet.Load(Json(run)).Capabilities[0] is { Id: "run", Tier: Tier.Suspicious, LoadsData: false });
        Test("an unknown field is refused", () => Refused(Json(run.Replace(@"""title""", @"""colour"": 1, ""title""")), "colour"));
        Test("a missing field is refused", () => Refused(Json(run.Replace(@"""title"": ""Runs"",", "")), "title"));
        Test("an unknown tier is refused", () => Refused(Json(run.Replace("suspicious", "scary")), "tier"));
        Test("the same id twice is refused", () => Refused(Json(run + "," + run), "more than once"));
        Test("a combo of unknown capabilities is refused", () =>
            Refused(Json(run, @"{ ""id"": ""c"", ""tier"": ""critical"", ""title"": ""C"", ""all"": [""run"", ""fly""] }"), "fly"));
        Test("a rule that matches nothing is refused", () => Refused(Json(run.Replace(@"""members"": [""A::B""]", "")), "matches nothing"));
        Test("a member without its type is refused", () => Refused(Json(run.Replace("A::B", "B")), "::"));
        Test("a flag that does not exist is refused", () => Refused(Json(run.Replace(@"""members"": [""A::B""]", @"""flags"": [""evil""]")), "evil"));
        Test("a broken expression is refused", () => Refused(Json(run.Replace(@"""members"": [""A::B""]", @"""texts"": [""(""]")), "run"));
        Test("a hash that is no hash is refused", () => Refused(Json(run, "", @"{ ""name"": ""Harmony"", ""sha256"": [""TODO""] }"), "Harmony"));
    }

    public static RuleSet Shipped() => RuleSet.Load(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "rules.json")));

    public static string Json(string capabilities, string combos = "", string libraries = "") =>
        $@"{{ ""rulesetVersion"": 1, ""capabilities"": [{capabilities}], ""combos"": [{combos}], ""knownLibraries"": [{libraries}] }}";

    /// <param name="reason">Has to be in the message, so that the mistake can be found.</param>
    private static bool Refused(string json, string reason)
    {
        try
        {
            RuleSet.Load(json);
            return false;
        }
        catch (InvalidDataException e)
        {
            return e.Message.Contains(reason);
        }
    }
}
