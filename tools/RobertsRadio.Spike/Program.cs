using System.Globalization;
using RobertsRadio.Core.FsApi;

if (args.Length == 0 || args.Contains("--help") || args.Contains("-h"))
{
    PrintUsage();
    return args.Length == 0 ? 1 : 0;
}

string? host = null;
string pin = "1234";
int port = 80;
string? outFile = null;
int? testSeekTo = null;

for (int i = 0; i < args.Length; i++)
{
    var arg = args[i];
    switch (arg)
    {
        case "--host": host = Next(args, ref i, "--host"); break;
        case "--pin": pin = Next(args, ref i, "--pin"); break;
        case "--port": port = int.Parse(Next(args, ref i, "--port"), CultureInfo.InvariantCulture); break;
        case "--out": outFile = Next(args, ref i, "--out"); break;
        case "--seek": testSeekTo = int.Parse(Next(args, ref i, "--seek"), CultureInfo.InvariantCulture); break;
        default:
            if (arg.StartsWith("-", StringComparison.Ordinal))
            {
                Console.Error.WriteLine($"Unknown argument: {arg}");
                PrintUsage();
                return 2;
            }
            // Allow positional: host [pin]
            if (host is null) host = arg;
            else pin = arg;
            break;
    }
}

if (string.IsNullOrWhiteSpace(host))
{
    Console.Error.WriteLine("--host is required.");
    PrintUsage();
    return 2;
}

var report = new List<string>();
void Log(string line = "")
{
    report.Add(line);
    Console.WriteLine(line);
}

var baseUri = new UriBuilder("http", host, port, "/fsapi").Uri;
Log("=== Roberts 93i / Frontier Silicon FSAPI Spike (.NET) ===");
Log($"Date:  {DateTimeOffset.Now:O}");
Log($"Radio: {host}:{port}");
Log($"Base:  {baseUri}");
Log($"Pin:   {pin}");
Log();

using var client = new FsApiClient(baseUri);

try
{
    var sid = await client.CreateSessionAsync(pin);
    Log($"[FS_OK] CREATE_SESSION sid={sid}");
}
catch (Exception ex)
{
    Log($"[FATAL] CREATE_SESSION failed: {ex.Message}");
    Save(report, outFile);
    return 1;
}

Log();
Log("## Device / Mode");
await ProbeGet(client, Log, "Friendly name", FsApiNodes.Sys.FRIENDLY_NAME);
await ProbeGet(client, Log, "Radio ID", FsApiNodes.Sys.RADIO_ID);
await ProbeGet(client, Log, "Version", FsApiNodes.Sys.VERSION);
await ProbeGet(client, Log, "Power", FsApiNodes.Sys.POWER);
await ProbeGet(client, Log, "Current mode", FsApiNodes.Sys.Mode.CURRENT);
await ProbeGet(client, Log, "Mode (readable)", FsApiNodes.Sys.Mode.READABLE);
await ProbeGet(client, Log, "Valid modes (scalar)", FsApiNodes.Sys.Mode.VALID_MODES);
await ProbeList(client, Log, "Valid modes (list)", FsApiNodes.Sys.Mode.VALID_MODES, 50);
await ProbeGet(client, Log, "Volume", FsApiNodes.Sys.Audio.VOLUME);
await ProbeGet(client, Log, "Mute", FsApiNodes.Sys.Audio.MUTE);
await ProbeGet(client, Log, "Volume steps", FsApiNodes.Sys.Audio.VOLUME_STEPS);

Log();
Log("## Now Playing / Seek (run while a track/station is active)");
await ProbeGet(client, Log, "Play status", FsApiNodes.Play.STATUS);
await ProbeGet(client, Log, "Play caps", FsApiNodes.Play.CAPS);
await ProbeGet(client, Log, "Name", FsApiNodes.Play.Info.NAME);
await ProbeGet(client, Log, "Text", FsApiNodes.Play.Info.TEXT);
await ProbeGet(client, Log, "Artist", FsApiNodes.Play.Info.ARTIST);
await ProbeGet(client, Log, "Album", FsApiNodes.Play.Info.ALBUM);
await ProbeGet(client, Log, "Graphic URI", FsApiNodes.Play.Info.GRAPHIC_URI);
var duration = await ProbeGet(client, Log, "Duration", FsApiNodes.Play.Info.DURATION);
var position = await ProbeGet(client, Log, "Position", FsApiNodes.Play.POSITION);
await ProbeGet(client, Log, "Shuffle", FsApiNodes.Play.SHUFFLE);
await ProbeGet(client, Log, "Repeat", FsApiNodes.Play.REPEAT);

Log();
Log("## Seek unit check (manual interpretation)");
Log($"  duration raw: {duration?.Raw ?? "<null>"} (type {duration?.Type ?? "?"})");
Log($"  position raw: {position?.Raw ?? "<null>"} (type {position?.Type ?? "?"})");
Log("  Compare to the radio display: 3:30 track => 210 means seconds, 210000 means milliseconds.");

Log();
Log("## Navigation (read-only; re-run per mode: Internet Radio, USB, DLNA/Media Player)");
await ProbeGet(client, Log, "Nav state", FsApiNodes.Nav.STATE);
await ProbeGet(client, Log, "Nav status", FsApiNodes.Nav.STATUS);
await ProbeGet(client, Log, "Nav numItems", FsApiNodes.Nav.NUM_ITEMS);
await ProbeGet(client, Log, "Nav caps", FsApiNodes.Nav.CAPS);
await ProbeGet(client, Log, "Nav errorStr", FsApiNodes.Nav.ERROR_STR);
await ProbeList(client, Log, "Nav list (first 10)", FsApiNodes.Nav.LIST, 10);

if (testSeekTo.HasValue)
{
    Log();
    Log("## Optional seek test");
    Log($"  Setting {FsApiNodes.Play.POSITION} = {testSeekTo.Value} (ensure a SEEKABLE track is playing)");
    try
    {
        await client.SetAsync(FsApiNodes.Play.POSITION, testSeekTo.Value);
        Log($"  [FS_OK] SET position={testSeekTo.Value}");
        await Task.Delay(800);
        await ProbeGet(client, Log, "Position after seek", FsApiNodes.Play.POSITION);
    }
    catch (Exception ex)
    {
        Log($"  [ERROR] seek failed: {ex.Message}");
    }
}

Log();
Log("## Next actions (manual, on the real radio)");
Log("  - Re-run this tool while the radio is in each mode: Internet Radio, USB, DLNA/Media Player.");
Log("  - For each mode, record netRemote.sys.mode value and the nav list output.");
Log("  - During USB/DLNA playback, confirm duration/position units and run with --seek 30.");
Log("  - Record any FS_NODE_DOES_NOT_EXIST / FS_NODE_BLOCKED responses in the node map.");
Log("  - Update src/RobertsRadio.Core/FsApi/FsApiNodes.cs with confirmed values.");

Save(report, outFile);
return 0;

static async Task<FsApiValue?> ProbeGet(FsApiClient client, Action<string> log, string name, string node)
{
    try
    {
        var value = await client.GetAsync(node);
        log($"[FS_OK] {name}");
        log($"  node:  {node}");
        log($"  type:  {value?.Type ?? "<null>"}");
        log($"  value: {value?.Raw ?? "<null>"}");
        return value;
    }
    catch (FsApiException ex)
    {
        log($"[{ex.Status ?? "ERROR"}] {name}");
        log($"  node:  {node}");
        log($"  error: {ex.Message}");
        return null;
    }
    catch (Exception ex)
    {
        log($"[ERROR] {name}");
        log($"  node:  {node}");
        log($"  error: {ex.Message}");
        return null;
    }
}

static async Task ProbeList(FsApiClient client, Action<string> log, string name, string node, int maxItems)
{
    try
    {
        var result = await client.ListGetNextAsync(node, -1, maxItems);
        log($"[{result.Status}] {name}");
        log($"  node:  LIST_GET_NEXT/{node}/-1?maxItems={maxItems}");
        log($"  items: {result.Items.Count}");
        foreach (var item in result.Items.Take(20))
        {
            var fields = string.Join(", ", item.Fields.Select(kv => $"{kv.Key}={kv.Value.Raw}"));
            log($"  - key={item.Key} {fields}");
        }
    }
    catch (FsApiException ex)
    {
        log($"[{ex.Status ?? "ERROR"}] {name}");
        log($"  node:  LIST_GET_NEXT/{node}");
        log($"  error: {ex.Message}");
    }
    catch (Exception ex)
    {
        log($"[ERROR] {name}");
        log($"  node:  LIST_GET_NEXT/{node}");
        log($"  error: {ex.Message}");
    }
}

static void Save(List<string> report, string? outFile)
{
    if (string.IsNullOrWhiteSpace(outFile)) return;
    var dir = Path.GetDirectoryName(outFile);
    if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
    File.WriteAllLines(outFile, report);
    Console.WriteLine();
    Console.WriteLine($"Report saved to: {outFile}");
}

static string Next(string[] args, ref int i, string name)
{
    if (i + 1 >= args.Length) throw new ArgumentException($"Missing value for {name}");
    i++;
    return args[i];
}

static void PrintUsage()
{
    Console.WriteLine("RobertsRadio.Spike - FSAPI probe for Roberts 93i");
    Console.WriteLine();
    Console.WriteLine("Usage:");
    Console.WriteLine("  dotnet run --project tools/RobertsRadio.Spike -- --host <radio-ip> [--pin 1234] [--out docs/m0-report.txt]");
    Console.WriteLine("  dotnet run --project tools/RobertsRadio.Spike -- --host <radio-ip> --pin 1234 --seek 30");
    Console.WriteLine();
    Console.WriteLine("Notes:");
    Console.WriteLine("  - Run while the radio is on the same network.");
    Console.WriteLine("  - Re-run in Internet Radio / USB / DLNA modes to capture mode keys and nav lists.");
    Console.WriteLine("  - Use --seek only while a seekable USB/DLNA track is playing.");
}
