using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json.Nodes;
using Kj.Core;

namespace Kj.Native;

/// <summary>Exportované funkce C (viz include/kjcore.h). Všechny řetězce jsou UTF-8 ukončené nulou.
/// Řetězce vrácené knihovnou alokuje knihovna a uvolňují se výhradně funkcí kj_free.
/// Žádná funkce nepropustí výjimku přes hranici C – chyby se vracejí v obálce JSON {"ok":false,"error":…}.</summary>
public static unsafe class Exports
{
    static readonly Dictionary<nint, Api> handles = new();
    static readonly object gate = new();
    static nint next;
    [ThreadStatic] static string? lastError;

    static Api? Get(nint h) { lock (gate) return handles.TryGetValue(h, out var a) ? a : null; }

    static string? Str(byte* p) => p == null ? null : Marshal.PtrToStringUTF8((nint)p);

    static byte* Alloc(string s)
    {
        var n = Encoding.UTF8.GetByteCount(s);
        var p = (byte*)NativeMemory.Alloc((nuint)n + 1);
        fixed (char* c = s) Encoding.UTF8.GetBytes(c, s.Length, p, n);
        p[n] = 0;
        return p;
    }

    static string Error(string msg) => new JsonObject { ["ok"] = false, ["error"] = msg }.ToJsonString();

    /// <summary>Verze ABI rozhraní (zvyšuje se při nekompatibilní změně).</summary>
    [UnmanagedCallersOnly(EntryPoint = "kj_abi", CallConvs = [typeof(CallConvCdecl)])]
    public static int Abi() => Api.ABI;

    /// <summary>Verze knihovny, např. "2.2.0" (statický řetězec, neuvolňovat).</summary>
    [UnmanagedCallersOnly(EntryPoint = "kj_version", CallConvs = [typeof(CallConvCdecl)])]
    public static byte* Version() => versionUtf8;
    static readonly byte* versionUtf8 = Alloc(Defs.APP_VER);

    /// <summary>Otevře instanci jádra nad úložištěm uživatele (NULL nebo "" = výchozí cesta). Vrací 0 při chybě.</summary>
    [UnmanagedCallersOnly(EntryPoint = "kj_open", CallConvs = [typeof(CallConvCdecl)])]
    public static nint Open(byte* storePath)
    {
        try
        {
            var api = new Api(Str(storePath));
            lock (gate) { var h = ++next; handles[h] = api; return h; }
        }
        catch (Exception e) { lastError = e.Message; return 0; }
    }

    /// <summary>Text poslední chyby kj_open v tomto vlákně (statický řetězec vlákna, platný do dalšího volání; neuvolňovat).</summary>
    [UnmanagedCallersOnly(EntryPoint = "kj_last_error", CallConvs = [typeof(CallConvCdecl)])]
    public static byte* LastError()
    {
        if (lastErrorBuf != null) { NativeMemory.Free(lastErrorBuf); lastErrorBuf = null; }
        if (lastError == null) return null;
        lastErrorBuf = Alloc(lastError);
        return lastErrorBuf;
    }
    [ThreadStatic] static byte* lastErrorBuf;

    /// <summary>Zavře instanci. Neplatný handle se ignoruje.</summary>
    [UnmanagedCallersOnly(EntryPoint = "kj_close", CallConvs = [typeof(CallConvCdecl)])]
    public static void Close(nint h) { lock (gate) handles.Remove(h); }

    /// <summary>Provede požadavek JSON {"cmd":"…",…}. Vrací vždy nenulový řetězec s obálkou JSON (uvolnit kj_free).</summary>
    [UnmanagedCallersOnly(EntryPoint = "kj_call", CallConvs = [typeof(CallConvCdecl)])]
    public static byte* Call(nint h, byte* request)
    {
        try
        {
            var api = Get(h);
            if (api == null) return Alloc(Error("neplatný handle"));
            var req = Str(request);
            if (req == null) return Alloc(Error("požadavek je NULL"));
            return Alloc(api.Call(req));
        }
        catch (Exception e) { return Alloc(Error(e.Message)); }
    }

    /// <summary>Totéž co kj_call, ale příkaz a parametry odděleně: params je objekt JSON nebo NULL.</summary>
    [UnmanagedCallersOnly(EntryPoint = "kj_cmd", CallConvs = [typeof(CallConvCdecl)])]
    public static byte* Cmd(nint h, byte* cmd, byte* parameters)
    {
        try
        {
            var api = Get(h);
            if (api == null) return Alloc(Error("neplatný handle"));
            var c = Str(cmd);
            if (string.IsNullOrEmpty(c)) return Alloc(Error("chybí cmd"));
            var p = Str(parameters);
            JsonObject o;
            if (string.IsNullOrWhiteSpace(p)) o = new JsonObject();
            else
            {
                try { o = JsonNode.Parse(p) as JsonObject ?? throw new ArgumentException("parametry musí být objekt JSON"); }
                catch (System.Text.Json.JsonException e) { return Alloc(Error("neplatný JSON: " + e.Message)); }
            }
            o["cmd"] = c;
            return Alloc(api.Call(o.ToJsonString()));
        }
        catch (Exception e) { return Alloc(Error(e.Message)); }
    }

    /// <summary>Uvolní řetězec vrácený kj_call / kj_cmd. NULL se ignoruje.</summary>
    [UnmanagedCallersOnly(EntryPoint = "kj_free", CallConvs = [typeof(CallConvCdecl)])]
    public static void Free(byte* p) { if (p != null) NativeMemory.Free(p); }

    /* ---------- pomocné funkce pro práci s odpovědí JSON bez knihovny JSON v C ---------- */

    static JsonNode? At(byte* json, byte* path)
    {
        var node = JsonNode.Parse(Str(json) ?? "null");
        foreach (var part in (Str(path) ?? "").Split('.', StringSplitOptions.RemoveEmptyEntries))
        {
            if (node is JsonArray arr && int.TryParse(part, out var i)) node = i >= 0 && i < arr.Count ? arr[i] : null;
            else if (node is JsonObject obj) node = obj[part];
            else return null;
            if (node == null) return null;
        }
        return node;
    }

    /// <summary>Vrátí hodnotu na cestě (např. "result.items.0.protection") jako text JSON; NULL, pokud není. Uvolnit kj_free.</summary>
    [UnmanagedCallersOnly(EntryPoint = "kj_json_get", CallConvs = [typeof(CallConvCdecl)])]
    public static byte* JsonGet(byte* json, byte* path)
    {
        try { var n = At(json, path); return n == null ? null : Alloc(n.ToJsonString()); }
        catch { return null; }
    }

    /// <summary>Vrátí hodnotu na cestě jako prostý text (řetězec bez uvozovek, číslo, true/false); NULL, pokud není. Uvolnit kj_free.</summary>
    [UnmanagedCallersOnly(EntryPoint = "kj_json_get_string", CallConvs = [typeof(CallConvCdecl)])]
    public static byte* JsonGetString(byte* json, byte* path)
    {
        try
        {
            var n = At(json, path);
            if (n == null) return null;
            return Alloc(n is JsonValue v && v.GetValueKind() == System.Text.Json.JsonValueKind.String ? v.GetValue<string>() : n.ToJsonString());
        }
        catch { return null; }
    }

    /// <summary>Načte číslo na cestě do *out. Vrací 1 při úspěchu, 0 jinak.</summary>
    [UnmanagedCallersOnly(EntryPoint = "kj_json_get_number", CallConvs = [typeof(CallConvCdecl)])]
    public static int JsonGetNumber(byte* json, byte* path, double* result)
    {
        try
        {
            if (At(json, path) is JsonValue v && v.GetValueKind() == System.Text.Json.JsonValueKind.Number) { if (result != null) *result = v.GetValue<double>(); return 1; }
            return 0;
        }
        catch { return 0; }
    }

    /// <summary>Počet prvků pole (nebo vlastností objektu) na cestě; -1, pokud není.</summary>
    [UnmanagedCallersOnly(EntryPoint = "kj_json_count", CallConvs = [typeof(CallConvCdecl)])]
    public static int JsonCount(byte* json, byte* path)
    {
        try { return At(json, path) switch { JsonArray a => a.Count, JsonObject o => o.Count, _ => -1 }; }
        catch { return -1; }
    }
}
