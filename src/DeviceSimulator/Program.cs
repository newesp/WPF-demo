using SmartRoomControl.DeviceSimulator.Devices;
using SmartRoomControl.DeviceSimulator.Hosting;
using SmartRoomControl.Shared.Models;

Console.Title = "SmartRoom AV Device Simulator (TCP :5001-5004)";

var proj = new DisplaySimulatedDevice("proj", "主投影機 (Extron)", DeviceType.Projector, 42);
var wall = new DisplaySimulatedDevice("wall", "LED 電視牆", DeviceType.VideoWall, 38);
var matrix = new MatrixSwitcherDevice();
var audio = new AudioDspDevice();

var hosts = new Dictionary<string, SimulatedDeviceHost>(StringComparer.OrdinalIgnoreCase)
{
    ["proj"] = new SimulatedDeviceHost(proj, 5001),
    ["wall"] = new SimulatedDeviceHost(wall, 5002),
    ["matrix"] = new SimulatedDeviceHost(matrix, 5003),
    ["audio"] = new SimulatedDeviceHost(audio, 5004)
};

foreach (var host in hosts.Values)
{
    host.LogMessage += Console.WriteLine;
    await host.StartAsync();
}

PrintBanner();
PrintHelp();

while (true)
{
    Console.Write("sim> ");
    var input = Console.ReadLine();
    if (input is null)
    {
        break;
    }

    var parts = input.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries);
    if (parts.Length == 0)
    {
        continue;
    }

    var cmd = parts[0].ToLowerInvariant();
    if (cmd is "quit" or "exit")
    {
        break;
    }

    switch (cmd)
    {
        case "help":
            PrintHelp();
            break;

        case "status":
            PrintStatus(hosts);
            break;

        case "delay":
            if (parts.Length == 3 && hosts.TryGetValue(parts[1], out var delayHost) && int.TryParse(parts[2], out var ms) && ms >= 0)
            {
                delayHost.DelayMs = ms;
                Console.WriteLine($"OK: [{delayHost.Device.Code}] response delay set to {ms} ms.");
            }
            else
            {
                Console.WriteLine("Usage: delay <proj|wall|matrix|audio> <ms>");
            }
            break;

        case "drop":
            if (parts.Length == 2 && hosts.TryGetValue(parts[1], out var dropHost))
            {
                await dropHost.DropAsync();
            }
            else
            {
                Console.WriteLine("Usage: drop <proj|wall|matrix|audio>");
            }
            break;

        case "up":
            if (parts.Length == 2 && hosts.TryGetValue(parts[1], out var upHost))
            {
                await upHost.StartAsync();
            }
            else
            {
                Console.WriteLine("Usage: up <proj|wall|matrix|audio>");
            }
            break;

        case "overheat":
            if (parts.Length == 2 && hosts.TryGetValue(parts[1], out var hotHost) && hotHost.Device is DisplaySimulatedDevice hotDisplay)
            {
                hotDisplay.SetTemperature(80);
                var evt = hotDisplay.BuildTelemetryEvent();
                if (evt is not null)
                {
                    await hotHost.PushTelemetryAsync(evt);
                }
                Console.WriteLine($"OK: [{hotDisplay.Code}] temperature set to 80C (OVERHEAT).");
            }
            else
            {
                Console.WriteLine("Usage: overheat <proj|wall>");
            }
            break;

        case "cool":
            if (parts.Length == 2 && hosts.TryGetValue(parts[1], out var coolHost) && coolHost.Device is DisplaySimulatedDevice coolDisplay)
            {
                var normalTemp = coolDisplay.Code == "proj" ? 45 : 38;
                coolDisplay.SetTemperature(normalTemp);
                var evt = coolDisplay.BuildTelemetryEvent();
                if (evt is not null)
                {
                    await coolHost.PushTelemetryAsync(evt);
                }
                Console.WriteLine($"OK: [{coolDisplay.Code}] temperature restored to {normalTemp}C.");
            }
            else
            {
                Console.WriteLine("Usage: cool <proj|wall>");
            }
            break;

        case "err":
            if (parts.Length == 2 && hosts.TryGetValue(parts[1], out var errHost))
            {
                errHost.ForceNextError = true;
                Console.WriteLine($"OK: [{errHost.Device.Code}] next command will return ERR BUSY.");
            }
            else
            {
                Console.WriteLine("Usage: err <proj|wall|matrix|audio>");
            }
            break;

        default:
            Console.WriteLine($"Unknown command '{cmd}'. Type 'help' for available commands.");
            break;
    }
}

foreach (var host in hosts.Values)
{
    await host.DisposeAsync();
}

static void PrintBanner()
{
    Console.WriteLine("==================================================================");
    Console.WriteLine("  SmartRoom AV Hardware Simulator (Extron + Biamp TCP Endpoints)");
    Console.WriteLine("  proj   -> 127.0.0.1:5001  (Projector)");
    Console.WriteLine("  wall   -> 127.0.0.1:5002  (VideoWall)");
    Console.WriteLine("  matrix -> 127.0.0.1:5003  (MatrixSwitcher)");
    Console.WriteLine("  audio  -> 127.0.0.1:5004  (AudioDsp)");
    Console.WriteLine("==================================================================");
}

static void PrintHelp()
{
    Console.WriteLine("Fault Injection Commands:");
    Console.WriteLine("  delay <dev> <ms>   Set reply latency (e.g., delay proj 800 | delay proj 3000)");
    Console.WriteLine("  drop <dev>         Drop TCP listener (simulate offline)");
    Console.WriteLine("  up <dev>           Restore TCP listener (triggers client auto-reconnect)");
    Console.WriteLine("  overheat <dev>     Set temp=80C & push EVT OVERHEAT (proj | wall)");
    Console.WriteLine("  cool <dev>         Restore normal temp & push EVT (proj | wall)");
    Console.WriteLine("  err <dev>          Force next command to reply ERR BUSY");
    Console.WriteLine("  status             Show all device states, ports, and fault settings");
    Console.WriteLine("  help | quit        Show help or exit");
}

static void PrintStatus(IReadOnlyDictionary<string, SimulatedDeviceHost> hosts)
{
    foreach (var host in hosts.Values)
    {
        var listening = host.IsListening ? $"UP:{host.ListeningPort}" : "DOWN";
        Console.WriteLine(
            $"  {host.Device.Code,-6} | {listening,-8} | Clients={host.ConnectedClientCount} | Delay={host.DelayMs}ms | ForceErr={host.ForceNextError} | {host.Device.GetStatusSummary()}");
    }
}
