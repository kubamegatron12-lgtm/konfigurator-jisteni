using System.Text.Json.Nodes;
using Kj.Core;
using Xunit;

namespace Kj.Tests;

/// <summary>Rozhraní JSON pro jiné aplikace (stejné rozhraní volá nativní knihovna kjcore přes C).</summary>
public class ApiTests
{
    static Api New() => new(Path.Combine(Path.GetTempPath(), "kj-api-" + Guid.NewGuid(), "db-user.json"));
    static JsonNode Ok(Api a, JsonObject req)
    {
        var r = JsonNode.Parse(a.Call(req.ToJsonString()))!.AsObject();
        Assert.True(r["ok"]!.GetValue<bool>(), r["error"]?.ToString());
        return r["result"]!;
    }

    [Fact(DisplayName = "API: chyby se vrací jako JSON, výjimky neunikají")]
    public void Errors()
    {
        var a = New();
        foreach (var bad in new[] { "nejde o JSON", "[]", "{}", "{\"cmd\":\"neznamy\"}", "{\"cmd\":\"evaluate\"}" })
        {
            var r = JsonNode.Parse(a.Call(bad))!; Assert.False(r["ok"]!.GetValue<bool>()); Assert.False(string.IsNullOrEmpty(r["error"]!.ToString()));
        }
    }

    [Fact(DisplayName = "API: projekt, spotřebiče, vlastnosti, vyhodnocení, výkres, kusovník, portál")]
    public void Workflow()
    {
        var a = New();
        Assert.Equal(Api.ABI, Ok(a, new() { ["cmd"] = "version" })["abi"]!.GetValue<int>());
        var defs = Ok(a, new() { ["cmd"] = "definitions" });
        Assert.Contains(defs["ac_loads"]!.AsArray(), x => x!["key"]!.ToString() == "socket");
        var prj = Ok(a, new() { ["cmd"] = "project_new", ["settings"] = new JsonObject { ["name"] = "RH", ["code"] = "+RH", ["earth"] = "TN-C-S", ["supply"] = "3f400NPE" } });
        var r = Ok(a, new() { ["cmd"] = "item_new", ["project"] = prj.DeepClone(), ["kind"] = "ac", ["type"] = "socket", ["name"] = "Zásuvky kuchyň" });
        prj = r["project"]!; var id = r["item_id"]!.ToString();
        // změna druhu spotřebiče přes formulář vlastností (navazující úpravy jako v dialogu)
        prj = Ok(a, new() { ["cmd"] = "item_set", ["project"] = prj.DeepClone(), ["item_id"] = id, ["key"] = "length", ["value"] = 40 })["project"]!;
        var props = Ok(a, new() { ["cmd"] = "properties", ["project"] = prj.DeepClone(), ["item_id"] = id });
        Assert.Equal("-XD1", props["header"]!["bmk"]!.ToString());
        var len = props["sections"]!.AsArray().SelectMany(s => s!["fields"]!.AsArray()).First(f => f!["key"]!.ToString() == "length");
        Assert.Equal("40", len!["value"]!.ToString());
        var ev = Ok(a, new() { ["cmd"] = "evaluate", ["project"] = prj.DeepClone() });
        var item = ev["items"]![0]!;
        Assert.True(item["pass"]!.GetValue<bool>()); Assert.StartsWith("B", item["protection"]!.ToString());
        Assert.NotEmpty(item["messages"]!.AsArray()); Assert.NotEmpty(ev["bom"]!["rows"]!.AsArray());
        // ruční volba kabelu z nabídky override (stejně jako v dialogu vlastností)
        var cabOv = item["devices"]!.AsArray().First(d => d!["override"]?["key"]?.ToString() == "selCab")!["override"]!;
        var opt = cabOv["options"]!.AsArray().Last()!["value"]!.ToString();
        var prj2 = Ok(a, new() { ["cmd"] = "item_set", ["project"] = prj.DeepClone(), ["item_id"] = id, ["key"] = "selCab", ["value"] = opt })["project"]!;
        Assert.Contains(opt.Replace('.', ','), Ok(a, new() { ["cmd"] = "evaluate", ["project"] = prj2.DeepClone() })["items"]![0]!["cable"]!.ToString());
        var sc = Ok(a, new() { ["cmd"] = "schematic", ["project"] = prj.DeepClone(), ["page"] = "AC" });
        Assert.True(sc["prims"]!.AsArray().Count > 100); Assert.Equal(id, sc["hits"]![0]!["id"]!.ToString());
        Assert.Contains(sc["prims"]!.AsArray(), p => p!["k"]!.ToString() == "text" && p["text"]!.ToString() == "-XD1");
        Assert.StartsWith("\uFEFF", Ok(a, new() { ["cmd"] = "bom_csv", ["project"] = prj.DeepClone() })["csv"]!.ToString());
        // portál: vyhledání, přiřazení, vložení
        var hits = Ok(a, new() { ["cmd"] = "portal_search", ["query"] = "LTE-16B-1" });
        var key = hits["entries"]![0]!["key"]!.ToString();
        prj = Ok(a, new() { ["cmd"] = "portal_assign", ["project"] = prj.DeepClone(), ["item_id"] = id, ["key"] = key })["project"]!;
        Assert.Equal("LTE-16B-1", Ok(a, new() { ["cmd"] = "evaluate", ["project"] = prj.DeepClone() })["items"]![0]!["devices"]![0]!["rows"]![0]!["value"]!.ToString());
        prj = Ok(a, new() { ["cmd"] = "portal_insert", ["project"] = prj.DeepClone(), ["key"] = key, ["qty"] = 2 })["project"]!;
        Assert.Single(prj["extra"]!.AsArray());
        var bad = JsonNode.Parse(a.Call(new JsonObject { ["cmd"] = "portal_assign", ["project"] = prj.DeepClone(), ["item_id"] = id, ["key"] = "terminal|A2C 4" }.ToJsonString()))!;
        Assert.False(bad["ok"]!.GetValue<bool>());
        Assert.Equal(1, Ok(a, new() { ["cmd"] = "parts_import", ["keys"] = new JsonArray(key) })["added"]!.GetValue<int>());
        Assert.Single(Ok(a, new() { ["cmd"] = "parts_list" }).AsArray());
        Assert.True(Ok(a, new() { ["cmd"] = "icon", ["sym"] = "motor" })["prims"]!.AsArray().Count > 0);
        Assert.Equal("#000000", Ok(a, new() { ["cmd"] = "colors", ["dark"] = false })["pen"]!.ToString());
        // projekt z celého souboru .kjp
        var kjp = new JsonObject { ["app"] = "konfigurator-jisteni", ["prj"] = prj.DeepClone() };
        Assert.Single(Ok(a, new() { ["cmd"] = "evaluate", ["project"] = kjp })["items"]!.AsArray());
    }
}
