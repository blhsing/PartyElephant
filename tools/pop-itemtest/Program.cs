// The Jingle Pop item play-test without a TV: runs a 12-bot match with PopOptions.ItemTest (every item and talent in turn, JinglePop.ItemTest.cs)
// and records what the phones saw around every step, as the server sends it (CoreJson, the view message with its tick):
//   <out>/pop-itemtest.json   { arena, pc, slots: {id: slot}, steps: [...], captures: [{ name, step, code, who, role, views: [view message, ...] }] }
// Per step: the user's phone 0.25, 0.9 and 1.8 s after the use (roles a, b, c), the phone of the rival nearest behind the user 0.9 s after it (w:
// a rival's eye on traps, flames and guards), and the phone of the kart each result happened to (r1, r2: hit, pop, block, shield, reflect, bang ...).
// Each capture holds the 0.6 s of views (every 2 ticks) up to its moment, so the phone renderer can replay them (web/test/pop-items.html,
// web/test/pop-items-shots.mjs). Also prints one line per step: who, what, the results (a quick check that every item does something).
// Run:  dotnet run --project tools/pop-itemtest -- [outDir=.local/itemtest] [seed=7] [players=12]
using System.Text.Json;
using System.Text.Json.Nodes;
using PartyElephant.Core;
using PartyElephant.Core.Contracts;
using PartyElephant.Core.Minigames;

string outDir = Path.GetFullPath(args.Length > 0 ? args[0] : Path.Combine(".local", "itemtest"));
int seed = args.Length > 1 ? int.Parse(args[1]) : 7, n = args.Length > 2 ? int.Parse(args[2]) : 12;
Directory.CreateDirectory(outDir);

var g = new JinglePop { Options = new PopOptions { ItemTest = true } };
var players = Enumerable.Range(0, n).Select(i => new MinigamePlayer(100 + i * 3, i, $"Bot{i}", $"av{i}", true)).ToList();
var rngs = players.ToDictionary(p => p.PlayerId, p => new Random(seed * 31 + p.PlayerId));
g.Start(players, seed, false);
var inputs = new Dictionary<int, PlayerInput>();

const int Every = 2, Ring = 18;      // a view every 2 ticks (30 Hz), 0.6 s kept
var ring = players.ToDictionary(p => p.PlayerId, _ => new Queue<JsonNode>());
var captures = new JsonArray();
var steps = new JsonArray();
var pending = new List<(int At, int Who, string Role)>();
int step = -1, code = -1, tester = -1, useTick = -1, results = 0;
var log = new List<string>();

JsonNode ViewMsg(int id, bool full)
{
    var v = g.PhoneView(id, full)!;
    var node = JsonNode.Parse(JsonSerializer.Serialize(v, v.GetType(), CoreJson.Options))!.AsObject();
    var msg = new JsonObject { ["t"] = "view", ["k"] = g.TickNo };
    foreach (var kv in node.ToList()) { node.Remove(kv.Key); msg[kv.Key] = kv.Value; }
    return msg;
}

string Name(int c) => c >= 100 ? "talent-" + PopTalents.Ids[c - 100] : JinglePop.ItemName(c);

void Capture(int who, string role)
{
    var views = new JsonArray();
    views.Add(ViewMsg(who, true).DeepClone());           // the first one is a full view (the arena, the player count)
    foreach (var v in ring[who]) views.Add(v.DeepClone());
    captures.Add(new JsonObject { ["name"] = $"it{step:00}_{Name(code)}_{role}", ["step"] = step, ["code"] = code, ["who"] = who, ["role"] = role, ["views"] = views });
}

int NearestBehind(int id)
{
    var me = g.GetKart(id);
    float fx = MathF.Sin(me.Heading), fz = -MathF.Cos(me.Heading);
    int best = -1; float bd = float.MaxValue;
    foreach (var p in players)
    {
        if (p.PlayerId == id) continue;
        var o = g.GetKart(p.PlayerId);
        if (o.State is not ("drive" or "drift" or "air")) continue;
        float dx = o.X - me.X, dz = o.Z - me.Z, d = MathF.Sqrt(dx * dx + dz * dz);
        float score = d + (dx * fx + dz * fz < 0 ? 0 : 25f);       // behind first
        if (score < bd) { bd = score; best = p.PlayerId; }
    }
    return best;
}

void Flush()
{
    if (step < 0) return;
    string line = $"step {step:00} {Name(code)}: {string.Join(", ", log)}";
    Console.WriteLine(line);
    steps.Add(new JsonObject { ["step"] = step, ["code"] = code, ["name"] = Name(code), ["log"] = line });
    log.Clear();
}

int maxTicks = 60 * 400;
for (int t = 0; t < maxTicks && !g.IsFinished; t++)
{
    foreach (var p in players) inputs[p.PlayerId] = g.BotInput(p.PlayerId, rngs[p.PlayerId], BotSkill.Hard);
    g.Tick(inputs);
    var f = (PopFrame)g.Snapshot();
    if (g.TickNo % Every == 0)
        foreach (var p in players)
        {
            var q = ring[p.PlayerId];
            q.Enqueue(ViewMsg(p.PlayerId, false));
            while (q.Count > Ring) q.Dequeue();
        }
    foreach (var e in f.Ev)
    {
        if (e.T != f.T) continue;
        int v = (int)(e.V ?? 0);
        switch (e.K)
        {
            case "itemTest":
                Flush();
                step++; code = v; tester = e.P; useTick = -1; results = 0;
                log.Add($"by {e.P}");
                break;
            case "itemTestSkip": Console.WriteLine($"skipped {Name(v)}"); break;
            case "itemTestRepick": { var kk = g.GetKart(e.P); log.Add($"repick({e.P} {kk.State} gr={kk.Grounded} y={kk.Y:0.0})"); break; }
            case "itemUse" or "talent" when e.P == tester && useTick < 0:
                useTick = g.TickNo;
                log.Add($"use@{g.TickNo / 60.0:0.0}s");
                pending.Add((g.TickNo + 15, tester, "a"));
                pending.Add((g.TickNo + 54, tester, "b"));
                pending.Add((g.TickNo + 108, tester, "c"));
                if (NearestBehind(tester) is int w and >= 0) pending.Add((g.TickNo + 54, w, "w"));
                break;
            case "itemHit" or "pop" or "steal" or "block" or "shield" or "reflect" or "bang" or "wound" or "inflate" or "switch" or "elim" or "tow":
                if (useTick < 0 || g.TickNo - useTick > 360) break;
                if (e.P != tester && e.Q != tester) break;
                log.Add($"{e.K}(p={e.P} q={e.Q} v={v})@+{(g.TickNo - useTick) / 60.0:0.00}s");
                int who = e.K is "bang" or "inflate" or "tow" ? tester : e.P;
                if (results++ < 2 && who >= 0) pending.Add((g.TickNo + 8, who, "r" + results + e.K));
                break;
        }
    }
    for (int i = pending.Count - 1; i >= 0; i--)
        if (g.TickNo >= pending[i].At) { Capture(pending[i].Who, pending[i].Role); pending.RemoveAt(i); }
    if (step >= JinglePop.ItemTestSteps.Length - 1 && useTick >= 0 && g.TickNo - useTick > 400) break;
}
Flush();

var slots = new JsonObject();
foreach (var p in players) slots[p.PlayerId.ToString()] = p.Slot + 1;
var doc = new JsonObject { ["arena"] = g.Model.Data.Id, ["pc"] = n, ["seed"] = seed, ["slots"] = slots, ["steps"] = steps, ["captures"] = captures };
string file = Path.Combine(outDir, "pop-itemtest.json");
File.WriteAllText(file, doc.ToJsonString());
Console.WriteLine($"{captures.Count} captures of {steps.Count} steps -> {file} ({new FileInfo(file).Length / 1024} KB)");
