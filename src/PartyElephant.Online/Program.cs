// Party Elephant Online: the perpetual online game service (docs/ONLINE_SERVICE_PLAN.md, docs/ONLINE_CONTRACT.md).
//   PartyElephant.Online.exe                                 the service (Windows service on aiservices; the fallback host)
//   PartyElephant.Online.exe export-store <file> [<db>]      a consistent single-file copy of the player store (default: the data
//                                                            folder's players.db), opened read-only, for the move to Azure
//                                                            (docs/AZURE_GAME_SERVER_PLAN.md "Cutover") and for backups
if (args.Length > 0 && args[0] == "export-store")
{
    if (args.Length < 2) { Console.Error.WriteLine("usage: PartyElephant.Online.exe export-store <file> [<players.db>]"); return 2; }
    var source = args.Length > 2 ? args[2] : Path.Combine(new PartyElephant.Online.OnlineOptions().ResolveDataDir(), "players.db");
    PartyElephant.Online.Store.StoreSnapshots.ExportCopy(source, args[1]);
    Console.WriteLine($"exported {source} -> {args[1]} ({new FileInfo(args[1]).Length:N0} bytes)");
    return 0;
}
var app = PartyElephant.Online.OnlineApp.Build(args);
app.Run();
return 0;
