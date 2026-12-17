// Použití: Kj.Replay <požadavky.jsonl> <odpovědi.jsonl> <úložiště.json>
if (args.Length < 3) { Console.Error.WriteLine("použití: Kj.Replay <požadavky.jsonl> <odpovědi.jsonl> <úložiště.json>"); return 2; }
var api = new Kj.Core.Api(args[2]);
using var o = new StreamWriter(args[1], false, new System.Text.UTF8Encoding(false));
var n = 0;
foreach (var l in File.ReadLines(args[0])) { var t = l.TrimEnd('\r'); if (t.Length == 0) continue; o.Write(api.Call(t)); o.Write('\n'); n++; }
Console.WriteLine($"přehráno požadavků: {n}");
return 0;
