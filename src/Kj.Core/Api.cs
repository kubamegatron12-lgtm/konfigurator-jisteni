using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Kj.Core;

/// <summary>Rozhraní jádra pro jiné aplikace (např. ElektroCAD): příkazy s JSON vstupem a výstupem.
/// Požadavek: {"cmd": "…", …parametry}. Odpověď: {"ok": true, "result": …} nebo {"ok": false, "error": "…"}.
/// Projekt se předává a vrací jako JSON ve formátu souboru .kjp (objekt „prj“), stav drží volající aplikace.
/// Instance je vázaná na úložiště uživatele (ceny, správa artiklů, online katalog); volání jsou serializovaná zámkem.</summary>
public sealed class Api
{
    public const int ABI = 1;
    readonly Session S;
    readonly object gate = new();

    public Api(string? storePath)
    {
        S = new Session(string.IsNullOrWhiteSpace(storePath) ? Session.DefaultStorePath() : storePath!);
        S.LoadStore(); orig = S.WS;
    }
    readonly Workspace orig;
    /// <summary>Uložení úložiště bez přepsání rozpracované zakázky konfigurátoru (API pracuje s projekty volajícího).</summary>
    void Save() { var keep = S.WS; S.WS = orig; try { S.SaveStore(); } finally { S.WS = keep; } }

    /// <summary>Zpracuje požadavek JSON a vrátí odpověď JSON (nikdy nevyhazuje výjimku).</summary>
    public string Call(string request)
    {
        lock (gate)
        {
            try
            {
                var req = JsonNode.Parse(request) as JsonObject ?? throw new ArgumentException("požadavek musí být objekt JSON");
                var cmd = req["cmd"]?.GetValue<string>() ?? throw new ArgumentException("chybí cmd");
                var result = Dispatch(cmd, req);
                return Json.Write(new JsonObject { ["ok"] = true, ["result"] = result });
            }
            catch (Exception e)
            {
                return Json.Write(new JsonObject { ["ok"] = false, ["error"] = e is JsonException ? "neplatný JSON: " + e.Message : e.Message });
            }
        }
    }

    static string Str(JsonObject r, string k, string def = "") => r[k] is JsonValue v ? (v.GetValueKind() == JsonValueKind.String ? v.GetValue<string>() : v.ToJsonString()) : def;
    static double Num(JsonObject r, string k, double def) => r[k] is JsonValue v && v.GetValueKind() == JsonValueKind.Number ? v.GetValue<double>() : r[k] is JsonValue s && double.TryParse(s.ToString().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : def;
    static bool Bool(JsonObject r, string k, bool def) => r[k] is JsonValue v && v.GetValueKind() is JsonValueKind.True or JsonValueKind.False ? v.GetValue<bool>() : def;
    static JsonNode? N<T>(T v) => Json.Node(v);

    Project Prj(JsonObject r)
    {
        var p = r["project"] ?? throw new ArgumentException("chybí project");
        if (p is JsonObject o && o["prj"] is JsonObject inner) p = inner;      // celý soubor .kjp
        return S.LoadPrj(p);
    }
    Item ItemOf(Project p, JsonObject r)
    {
        var id = Str(r, "item_id");
        return p.Items.FirstOrDefault(x => x.Id == id) ?? throw new ArgumentException($"spotřebič {id} v projektu není");
    }
    static object ValueOf(JsonNode? n) => n is JsonValue v ? v.GetValueKind() switch
    {
        JsonValueKind.Number => v.GetValue<double>(), JsonValueKind.True => true, JsonValueKind.False => false, _ => v.ToString(),
    } : n?.ToJsonString() ?? "";

    JsonNode? Dispatch(string cmd, JsonObject r)
    {
        switch (cmd)
        {
            case "version":
                return new JsonObject { ["app"] = Defs.APP_NAME, ["version"] = Defs.APP_VER, ["abi"] = ABI, ["data_date"] = S.DB.BaseDate, ["devices"] = S.DB.DeviceCount, ["cables"] = S.DB.Cables.Count, ["store"] = S.StorePath, ["parts"] = S.Store.Parts.Count };

            case "definitions": return Definitions();

            case "colors": return N(Bool(r, "dark", false) ? Palette.Dark : Palette.Light);

            case "project_new":
                {
                    var o = r["settings"] as JsonObject ?? new JsonObject();
                    o = (JsonObject)o.DeepClone(); o["items"] ??= new JsonArray();
                    return N(S.LoadPrj(o));
                }

            case "project_normalize": return N(Prj(r));

            case "item_new":
                {
                    var p = Prj(r); var c = new Calc(S.DB, p);
                    string kind = Str(r, "kind"), type = Str(r, "type");
                    if (kind == "ac" && !Defs.LOAD.ContainsKey(type) || kind == "dc" && !Defs.DCT.ContainsKey(type) || kind is not ("ac" or "dc" or "pv")) throw new ArgumentException($"neznámý druh spotřebiče {kind}:{type}");
                    var it = c.MakeItem(kind, kind == "pv" ? "pv" : type); p.Items.Add(it);
                    if (r["x"] != null && r["y"] != null) { it.X = Math.Max(Layout.Snap(Num(r, "x", 0)), 160); it.Y = Math.Max(Layout.Snap(Num(r, "y", 0)), Layout.MinY(c, Calc.PageOf(it))); }
                    else Layout.AutoPlace(c, it);
                    if (r["name"] != null) it.Name = Str(r, "name");
                    return new JsonObject { ["project"] = N(p), ["item_id"] = it.Id };
                }

            case "item_remove":
                {
                    var p = Prj(r); var it = ItemOf(p, r); p.Items.Remove(it); return new JsonObject { ["project"] = N(p) };
                }

            case "item_duplicate":
                {
                    var p = Prj(r); var src = ItemOf(p, r); var it = Json.DeepClone(src); it.Id = Ids.NewIid(); it.Num = ++p.Seq;
                    p.Items.Add(it); Layout.AutoPlace(new Calc(S.DB, p), it); return new JsonObject { ["project"] = N(p), ["item_id"] = it.Id };
                }

            case "item_move":
                {
                    var p = Prj(r); var it = ItemOf(p, r); var c = new Calc(S.DB, p);
                    it.X = Math.Max(Layout.Snap(Num(r, "x", it.X)), 160); it.Y = Math.Max(Layout.Snap(Num(r, "y", it.Y)), Layout.MinY(c, Calc.PageOf(it)));
                    return new JsonObject { ["project"] = N(p) };
                }

            case "item_set":
                {
                    var p = Prj(r); var it = ItemOf(p, r);
                    var f = new Forms(() => WithPrj(p));
                    if (!f.Apply(it.Kind, it, Str(r, "key"), ValueOf(r["value"]))) throw new ArgumentException($"vlastnost {Str(r, "key")} nelze nastavit");
                    return new JsonObject { ["project"] = N(p) };
                }

            case "project_set":
                {
                    var p = Prj(r);
                    if (!Props.Set(p, Str(r, "key"), ValueOf(r["value"]))) throw new ArgumentException($"vlastnost {Str(r, "key")} nelze nastavit");
                    return new JsonObject { ["project"] = N(S.LoadPrj(Json.Node(p)!)) };
                }

            case "properties": return Properties(r);

            case "evaluate": return Evaluate(Prj(r));

            case "schematic":
                {
                    var p = Prj(r); var c = new Calc(S.DB, p); var (ev, sum) = c.Recalc();
                    var page = Str(r, "page", "AC").ToUpperInvariant() == "DC" ? "DC" : "AC";
                    var sc = Schematic.Page(c, page, ev, sum, Str(r, "title", p.Name), 1, Session.Pcode(new Workspace { Projects = { p } }, p, 0), Bool(r, "color", true), Bool(r, "grid", true));
                    return SceneJson(sc);
                }

            case "icon": return SceneJson(Schematic.Icon(Str(r, "sym", "box")));

            case "bom_csv":
                {
                    var p = Prj(r); var c = new Calc(S.DB, p); var (ev, sum) = c.Recalc(); var A = c.BomAggOf(ev, sum);
                    var keep = S.WS; S.WS = new Workspace { Name = p.Name, Projects = { p } };
                    try { return new JsonObject { ["csv"] = S.BomCsv(A, false) }; } finally { S.WS = keep; }
                }

            /* ----- datový portál a správa artiklů ----- */
            case "portal_search":
                {
                    string q = Str(r, "query"), mfr = Str(r, "mfr"), grp = Str(r, "group");
                    int limit = (int)Num(r, "limit", 200), offset = (int)Num(r, "offset", 0);
                    var list = Portal.All(S.DB).Where(e => (mfr == "" || e.Mfr == mfr) && (grp == "" || e.Group == grp) && Portal.Match(e, q)).ToList();
                    return new JsonObject { ["total"] = list.Count, ["entries"] = new JsonArray(list.Skip(offset).Take(limit).Select(e => (JsonNode?)EntryJson(e, false)).ToArray()) };
                }
            case "portal_manufacturers":
                return new JsonArray(Portal.All(S.DB).GroupBy(e => e.Mfr).OrderBy(g => g.Key).Select(g => (JsonNode?)new JsonObject
                {
                    ["mfr"] = g.Key, ["count"] = g.Count(), ["groups"] = new JsonArray(g.GroupBy(e => e.Group).Select(x => (JsonNode?)new JsonObject { ["group"] = x.Key, ["count"] = x.Count() }).ToArray()),
                }).ToArray());
            case "portal_entry":
                {
                    var e = Portal.Find(S.DB, Str(r, "key")) ?? throw new ArgumentException("artikl nenalezen");
                    return EntryJson(e, true);
                }
            case "portal_assign":
                {
                    var p = Prj(r); var it = ItemOf(p, r); var e = Portal.Find(S.DB, Str(r, "key")) ?? throw new ArgumentException("artikl nenalezen");
                    var err = new Calc(S.DB, p).AssignPart(it, e); if (err != null) throw new InvalidOperationException(err);
                    return new JsonObject { ["project"] = N(p) };
                }
            case "portal_insert":
                {
                    var p = Prj(r); var e = Portal.Find(S.DB, Str(r, "key")) ?? throw new ArgumentException("artikl nenalezen");
                    var keep = S.WS; S.WS = new Workspace { Projects = { p } };
                    try { var x = S.AddExtra(e, Num(r, "qty", 1), Str(r, "bmk"), Str(r, "note")); return new JsonObject { ["project"] = N(p), ["extra_id"] = x.Id }; }
                    finally { S.WS = keep; }
                }
            case "parts_list":
                return new JsonArray(S.Store.Parts.Select(x => (JsonNode?)new JsonObject
                {
                    ["key"] = x.Key, ["note"] = x.Note, ["imported"] = x.Imported, ["updated"] = x.Updated,
                    ["entry"] = EntryJson(new PortalEntry(x.List, x.Key, x.Data, Portal.MfrOf(x.List, x.Data), Portal.GroupOf(x.List, x.Data)), false),
                }).ToArray());
            case "parts_import":
                {
                    var keys = (r["keys"] as JsonArray ?? new()).Select(k => k?.ToString() ?? "").ToList();
                    var mode = Str(r, "mode", "both") switch { "new" => ImportMode.AddNew, "update" => ImportMode.UpdateExisting, _ => ImportMode.Both };
                    var (a, u, sk) = S.ImportParts(keys.Select(k => Portal.Find(S.DB, k)).Where(e => e != null).Select(e => e!), mode, Bool(r, "accessories", false));
                    Save(); return new JsonObject { ["added"] = a, ["updated"] = u, ["skipped"] = sk };
                }
            case "parts_remove":
                {
                    S.RemoveParts((r["keys"] as JsonArray ?? new()).Select(k => k?.ToString() ?? "")); Save(); return new JsonObject { ["count"] = S.Store.Parts.Count };
                }
            case "parts_sync_diffs":
                return new JsonArray(S.SyncDiffs().Select(d => (JsonNode?)new JsonObject { ["key"] = d.Local.Key, ["in_portal"] = d.Current != null, ["diffs"] = new JsonArray(d.Diffs.Select(x => (JsonNode?)x).ToArray()) }).ToArray());
            case "parts_sync":
                {
                    int n = S.SyncParts((r["keys"] as JsonArray ?? new()).Select(k => k?.ToString() ?? "")); Save(); return new JsonObject { ["updated"] = n };
                }
            case "commercial_csv":
                {
                    var keys = (r["keys"] as JsonArray ?? new()).Select(k => k?.ToString() ?? "");
                    return new JsonObject { ["csv"] = Portal.CommercialCsv(S.DB, keys.Select(k => Portal.Find(S.DB, k)).Where(e => e != null).Select(e => e!)) };
                }
            case "set_price":
                {
                    var code = Str(r, "code"); var v = Num(r, "price", 0);
                    if (v > 0) S.SetUserPrice(code, v); else { S.Store.Prices.Remove(code); S.BuildDb(); }
                    Save(); return new JsonObject { ["code"] = code };
                }
        }
        throw new ArgumentException($"neznámý příkaz {cmd}");
    }

    /// <summary>Session s daným projektem jako aktivním (pro Forms, které pracují s aktivním projektem).</summary>
    Session WithPrj(Project p) { S.WS = new Workspace { Projects = { p } }; return S; }

    JsonNode Definitions()
    {
        static JsonArray Arr<T>(IEnumerable<T> x, Func<T, JsonObject> f) => new(x.Select(v => (JsonNode?)f(v)).ToArray());
        return new JsonObject
        {
            ["networks"] = Arr(Defs.NET, kv => new JsonObject { ["key"] = kv.Key, ["label"] = kv.Value.Label, ["short"] = kv.Value.Short, ["phases"] = kv.Value.Ph, ["u"] = kv.Value.U, ["u0"] = kv.Value.U0, ["n"] = kv.Value.N, ["pe"] = kv.Value.Pe }),
            ["earthing"] = Arr(Defs.EARTH, kv => new JsonObject { ["key"] = kv.Key, ["label"] = kv.Value.Label, ["help"] = Defs.EARTH_HELP.GetValueOrDefault(kv.Key) ?? "" }),
            ["ac_loads"] = Arr(Defs.LOAD, kv => new JsonObject { ["key"] = kv.Key, ["label"] = kv.Value.Label, ["categories"] = new JsonArray(kv.Value.Cats.Select(c => (JsonNode?)c).ToArray()), ["symbol"] = kv.Value.Sym, ["bmk"] = kv.Value.Bmk, ["default_power_kw"] = Defs.ACDEF[kv.Key].Power, ["default_phases"] = Defs.ACDEF[kv.Key].Net }),
            ["dc_loads"] = Arr(Defs.DCT, kv => new JsonObject { ["key"] = kv.Key, ["label"] = kv.Value.Label, ["symbol"] = kv.Value.Sym, ["u"] = kv.Value.U, ["default_power_w"] = kv.Value.Power }),
            ["pv"] = new JsonObject { ["key"] = "pv", ["label"] = Defs.PV_LABEL, ["symbol"] = "pv" },
            ["protection"] = Arr(Defs.PROT, kv => new JsonObject { ["key"] = kv.Key, ["label"] = kv.Value }),
            ["install_methods"] = Arr(Engine.METHODS, kv => new JsonObject { ["key"] = kv.Key, ["label"] = kv.Value }),
            ["portal_groups"] = Arr(Portal.Lists, l => new JsonObject { ["list"] = l.List, ["label"] = l.Label }),
            ["units"] = new JsonObject { ["drawing_unit_mm"] = 0.25, ["grid"] = Layout.GRIDU, ["page_w"] = Layout.PAGE_W, ["page_h"] = Layout.PAGE_H },
        };
    }

    /// <summary>Formulář vlastností (kategorie a pole s aktuální hodnotou, volbami, viditelností a nápovědou).</summary>
    JsonNode Properties(JsonObject r)
    {
        var p = Prj(r); var id = Str(r, "item_id");
        object draft; string kind;
        if (id == "") { draft = p; kind = "prj"; } else { var it = ItemOf(p, r); draft = it; kind = it.Kind; }
        var forms = new Forms(() => WithPrj(p));
        var secs = new JsonArray();
        foreach (var s in forms.For(kind))
        {
            var fields = new JsonArray();
            foreach (var f in s.F)
            {
                string help = ""; try { help = f.Hf != null ? f.Hf(draft) : f.H ?? ""; } catch { }
                var o = new JsonObject
                {
                    ["key"] = f.K, ["label"] = f.L, ["type"] = f.T, ["value"] = Props.Str(draft, f.K),
                    ["visible"] = f.Show == null || f.Show(draft), ["enabled"] = f.Dis == null || !f.Dis(draft), ["help"] = help,
                };
                if (f.O != null) o["options"] = new JsonArray(f.O(draft).Select(x => (JsonNode?)new JsonObject { ["value"] = x.v, ["text"] = x.t }).ToArray());
                if (f.Step != null) o["step"] = f.Step; if (f.Min != null) o["min"] = f.Min; if (f.Max != null) o["max"] = f.Max;
                fields.Add(o);
            }
            secs.Add(new JsonObject { ["title"] = s.T, ["fields"] = fields });
        }
        var head = new JsonObject();
        if (draft is Item d)
        {
            var pc = Session.Pcode(new Workspace { Projects = { p } }, p, 0); var pg = Calc.PageOf(d);
            head["bmk"] = Calc.BmkOf(d); head["full_bmk"] = $"={pg}{pc}{Calc.BmkOf(d)}"; head["function"] = Calc.LabelOf(d); head["page"] = pg == "AC" ? $"={pg}{pc}/1  Hlavní rozvod AC" : $"={pg}{pc}/2  Rozvod DC";
        }
        return new JsonObject { ["kind"] = kind, ["header"] = head, ["sections"] = secs };
    }

    JsonNode Evaluate(Project p)
    {
        var c = new Calc(S.DB, p); var (EV, SUM) = c.Recalc(); var A = c.BomAggOf(EV, SUM);
        var items = new JsonArray();
        foreach (var it in p.Items)
        {
            var e = EV[it.Id];
            items.Add(new JsonObject
            {
                ["id"] = it.Id, ["bmk"] = Calc.BmkOf(it), ["name"] = it.Name, ["kind"] = it.Kind, ["type"] = it.Type, ["page"] = Calc.PageOf(it), ["icon"] = Calc.IconOf(it),
                ["pass"] = e.Pass, ["errors"] = e.Err, ["warnings"] = e.Warn, ["ib"] = R(e.Ib), ["p_kw"] = R(e.P), ["phase"] = e.Phase,
                ["protection"] = e.Short.Prot, ["rcd"] = e.Short.Rcd, ["cable"] = e.Short.Cab, ["du"] = e.Short.Du == null ? null : R(e.Short.Du.Value),
                ["manufacturer_choice"] = e.Mfr, ["error"] = e.Error,
                ["messages"] = new JsonArray(e.Msgs.Select(m => (JsonNode?)new JsonObject { ["cls"] = m.Cls, ["title"] = m.T, ["text"] = m.P, ["standard"] = m.Std }).ToArray()),
                ["kpis"] = new JsonArray(e.Kpis.Select(k => (JsonNode?)new JsonObject { ["label"] = k.K, ["value"] = k.V, ["sub"] = k.Sub, ["highlight"] = k.Hl }).ToArray()),
                ["meters"] = new JsonArray(e.Meters.Select(m => (JsonNode?)new JsonObject { ["label"] = m.Label, ["value"] = R(m.Val), ["max"] = R(m.Max), ["text"] = m.Txt, ["state"] = m.Cls }).ToArray()),
                ["devices"] = new JsonArray(e.Reco.Select(d => (JsonNode?)new JsonObject
                {
                    ["bmk"] = d.Bmk, ["function"] = d.Fn, ["price_vat"] = d.Pr?.Vat, ["price_state"] = d.Pr?.St,
                    ["rows"] = new JsonArray(d.Rows.Select(x => (JsonNode?)new JsonObject { ["label"] = x.K, ["value"] = x.V, ["cls"] = x.Cls, ["url"] = x.Url }).ToArray()),
                    ["documents"] = new JsonArray(d.Its.SelectMany(Db.DsLinks).Select(l => (JsonNode?)new JsonObject { ["label"] = l.Label, ["url"] = l.Url }).ToArray()),
                    ["override"] = d.Ov == null ? null : new JsonObject
                    {
                        ["key"] = d.Ov.Key, ["value"] = d.Ov.Val, ["auto_label"] = d.Ov.AutoLabel,
                        ["options"] = new JsonArray(d.Ov.Opts.Select(o => (JsonNode?)new JsonObject { ["value"] = o.Value, ["text"] = o.Text, ["group"] = o.Group }).ToArray()),
                    },
                }).ToArray()),
                ["bom"] = new JsonArray(e.Bom.Select(l => (JsonNode?)BomJson(l)).ToArray()),
            });
        }
        var sup = c.SupNet();
        return new JsonObject
        {
            ["items"] = items,
            ["summary"] = new JsonObject
            {
                ["supply"] = sup.Short, ["count_ac"] = SUM.Ac.Count, ["count_dc"] = SUM.Dc.Count, ["count_pv"] = SUM.Pvs.Count, ["failing"] = SUM.Bad.Count, ["errors"] = SUM.Err, ["warnings"] = SUM.Warn,
                ["p_ac_kw"] = R(SUM.Pac), ["beta"] = SUM.Beta, ["main_breaker_a"] = SUM.MainIn, ["i_max_a"] = R(SUM.Imax),
                ["phase_currents"] = new JsonObject { ["L1"] = R(SUM.Lph["L1"]), ["L2"] = R(SUM.Lph["L2"]), ["L3"] = R(SUM.Lph["L3"]) },
                ["dc_buses"] = new JsonArray(SUM.Groups.Where(g => g.Items.Count > 0).Select(g => (JsonNode?)new JsonObject { ["u"] = g.U, ["i"] = R(g.I), ["source_min_a"] = R(g.Src) }).ToArray()),
                ["price_vat"] = SUM.Tot.Vat, ["price_state"] = SUM.Tot.St,
            },
            ["bom"] = new JsonObject
            {
                ["rows"] = new JsonArray(A.Rows.Select(l => (JsonNode?)BomJson(l)).ToArray()), ["known_vat"] = R(A.Known), ["missing_prices"] = A.Missing,
            },
        };
    }
    static double R(double v) => double.IsFinite(v) ? Math.Round(v, 4) : 0;
    static JsonObject BomJson(BomLine l) => new()
    {
        ["pos"] = l.Pos, ["bmk"] = l.Bmks.Count > 0 ? string.Join(", ", l.Bmks) : l.Bmk, ["description"] = l.Desc, ["manufacturer"] = l.M, ["type_no"] = l.Code, ["order_no"] = l.Ord,
        ["qty"] = l.Q, ["unit"] = l.Unit, ["price_vat"] = l.Pr.Vat, ["price_state"] = l.Pr.St, ["verification"] = l.Ver,
    };

    JsonObject EntryJson(PortalEntry e, bool detail)
    {
        var pr = Portal.Price(S.DB, e);
        var o = new JsonObject
        {
            ["key"] = e.Key, ["list"] = e.List, ["manufacturer"] = e.Mfr, ["group"] = e.Group, ["article_no"] = Portal.ArticleNo(e), ["type_no"] = e.Code, ["order_no"] = e.Ord,
            ["description"] = Portal.Describe(e), ["price_vat"] = pr.Vat, ["price_state"] = pr.St, ["in_parts"] = S.DB.LocalKeys.Contains(e.Key), ["symbol"] = Portal.Symbol(e),
        };
        if (detail)
        {
            o["properties"] = new JsonArray(Portal.Properties(e).Select(p => (JsonNode?)new JsonObject { ["label"] = p.K, ["value"] = p.V }).ToArray());
            o["documents"] = new JsonArray(Db.DsLinks(e.D).Select(l => (JsonNode?)new JsonObject { ["label"] = l.Label, ["url"] = l.Url }).ToArray());
            o["accessories"] = new JsonArray(Portal.Accessories(S.DB, e).Select(a => (JsonNode?)EntryJson(a, false)).ToArray());
        }
        return o;
    }

    /// <summary>Scéna výkresu jako JSON: jednotky 0,25 mm, osa Y dolů; barvy jsou klíče palety (příkaz colors).</summary>
    public static JsonObject SceneJson(Scene sc)
    {
        static double V(double v) => Math.Round(v, 3);
        var prims = new JsonArray();
        foreach (var p in sc.P)
        {
            var o = new JsonObject();
            switch (p.K)
            {
                case PrimKind.Line: o["k"] = "line"; o["x1"] = V(p.X1); o["y1"] = V(p.Y1); o["x2"] = V(p.X2); o["y2"] = V(p.Y2); break;
                case PrimKind.Circle: o["k"] = "circle"; o["cx"] = V(p.X1); o["cy"] = V(p.Y1); o["r"] = V(p.R); break;
                case PrimKind.Rect: o["k"] = "rect"; o["x"] = V(p.X1); o["y"] = V(p.Y1); o["w"] = V(p.W); o["h"] = V(p.H); break;
                case PrimKind.Poly: o["k"] = "poly"; o["closed"] = p.Closed; o["pts"] = new JsonArray(p.Pts!.Select(x => (JsonNode?)V(x)).ToArray()); break;
                case PrimKind.Arc: o["k"] = "arc"; o["x1"] = V(p.X1); o["y1"] = V(p.Y1); o["x2"] = V(p.X2); o["y2"] = V(p.Y2); o["r"] = V(p.R); o["large"] = p.Large; o["clockwise"] = p.Sweep; break;
                case PrimKind.Bezier: o["k"] = "bezier"; o["x1"] = V(p.X1); o["y1"] = V(p.Y1); o["c1x"] = V(p.Pts![0]); o["c1y"] = V(p.Pts[1]); o["c2x"] = V(p.Pts[2]); o["c2y"] = V(p.Pts[3]); o["x2"] = V(p.X2); o["y2"] = V(p.Y2); break;
                case PrimKind.GridDots: o["k"] = "grid"; o["x"] = V(p.X1); o["y"] = V(p.Y1); o["w"] = V(p.W); o["h"] = V(p.H); o["step"] = V(p.R); break;
                case PrimKind.Text:
                    o["k"] = "text"; o["x"] = V(p.X1); o["y"] = V(p.Y1); o["text"] = p.Text; o["size"] = V(p.Size); o["anchor"] = p.Anchor; o["bold"] = p.Bold; o["mono"] = p.Mono;
                    if (p.Rot != 0) o["rot"] = p.Rot; o["fill"] = p.Fill; prims.Add(o); continue;
            }
            if (p.Stroke != null) { o["stroke"] = p.Stroke; o["sw"] = V(p.Sw); }
            if (p.Dash != null) o["dash"] = new JsonArray(p.Dash.Select(x => (JsonNode?)x).ToArray());
            if (p.Fill != null) o["fill"] = p.Fill;
            prims.Add(o);
        }
        return new JsonObject
        {
            ["w"] = V(sc.W), ["h"] = V(sc.H), ["prims"] = prims,
            ["hits"] = new JsonArray(sc.Hits.Select(h => (JsonNode?)new JsonObject { ["id"] = h.Id, ["x"] = V(h.X), ["y"] = V(h.Y), ["w"] = V(h.W), ["h"] = V(h.H), ["pass"] = h.Pass }).ToArray()),
        };
    }
}
