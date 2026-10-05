using System.Text;
using RoadFighter.Shared.Protocol;
using RoadFighter.TestClient;

// Использование: dotnet run --project src/RoadFighter.TestClient -- [host] [port]
Console.OutputEncoding = Encoding.UTF8;
Console.InputEncoding = Encoding.UTF8;

var host = args.Length > 0 ? args[0] : "127.0.0.1";
var port = args.Length > 1 ? int.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture) : ProtocolConstants.DefaultPort;

using var client = new ConsoleClient(host, port);
await client.RunAsync();
