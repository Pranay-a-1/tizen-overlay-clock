// Tests the parts that don't need a TV: dotnet run --project test
// "dotnet run --project test -- serve" keeps the settings page open for a look in a browser.
using System;
using System.IO;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using OverlayClock;

var folder = Directory.CreateTempSubdirectory("overlay-clock-").FullName;
int passed = 0, failed = 0;
void Check(string name, bool ok) { if (ok) passed++; else failed++; Console.WriteLine((ok ? "PASS " : "FAIL ") + name); }
string file = Path.Combine(folder, "timezone.txt");
var winter = new DateTime(2026, 1, 15, 12, 0, 0, DateTimeKind.Utc);
var summer = new DateTime(2026, 7, 15, 12, 0, 0, DateTimeKind.Utc);
ZoneSetting Fresh() { var z = new ZoneSetting(file); z.Load(); return z; }

var zone = Fresh();
Check("no file: the TV's own zone", zone.Now(winter) == winter + TimeZoneInfo.Local.GetUtcOffset(winter));
Check("India", zone.Set("Asia/Kolkata", "330") && zone.Now(winter).ToString("HH:mm") == "17:30");
Check("kept after a restart", Fresh().Now(winter).ToString("HH:mm") == "17:30");
Check("summer time follows", zone.Set("Europe/Berlin", "60") && zone.Now(winter).Hour == 13 && zone.Now(summer).Hour == 14);
Check("west of UTC", zone.Set("America/New_York", "-300") && zone.Now(winter).Hour == 7);
Check("unknown name: fixed offset", zone.Set("Mars/Base", "-210") && zone.Now(winter).ToString("HH:mm") == "08:30" && zone.Description.Contains("UTC-03:30"));
Check("fixed offset kept after a restart", Fresh().Now(winter).ToString("HH:mm") == "08:30");
var before = zone.Description;
Check("bad input refused", !zone.Set("../../etc/passwd", "0") && !zone.Set("Asia/Kolkata\n", "330") && !zone.Set("Asia/Kolkata", "9999") && !zone.Set("Asia/Kolkata", null) && !zone.Set("", "0") && zone.Description == before);
File.WriteAllText(file, "Asia/Kol");
var damaged = new ZoneSetting(file);
var threw = false;
try { damaged.Load(); } catch (FormatException) { threw = true; }
Check("damaged file: the TV's own zone", threw && damaged.Description.Contains("own setting"));
zone.Reset();
Check("back to the TV's own zone", !File.Exists(file) && zone.Description.Contains("own setting"));

var server = new SettingsServer(args.Length > 0 ? 18198 : 0, zone, () => "Overlay Clock test\ntime zone: " + zone.Description, _ => { });
server.Start();
new Thread(server.Run) { IsBackground = true }.Start();
var here = "127.0.0.1:" + server.Port;
if (args.Length > 0) { Console.WriteLine("http://" + here); Thread.Sleep(Timeout.Infinite); }
string Raw(params string[] pieces)
{
    using var c = new TcpClient("127.0.0.1", server.Port) { ReceiveTimeout = 4000 };
    var s = c.GetStream();
    foreach (var p in pieces) { s.Write(Encoding.UTF8.GetBytes(p)); s.Flush(); if (pieces.Length > 1) Thread.Sleep(60); }
    if (pieces.Length == 0) c.Client.Shutdown(SocketShutdown.Send);
    try { return new StreamReader(s).ReadToEnd(); } catch (IOException) { return ""; }
}
string Post(string body, string origin, string host) => Raw("POST /timezone HTTP/1.1\r\nHost: " + host + "\r\n" + (origin == null ? "" : "Origin: " + origin + "\r\n") + "Content-Length: " + Encoding.UTF8.GetByteCount(body) + "\r\n\r\n" + body);
const string Kolkata = "zone=Asia%2FKolkata&offset=330";
Check("page opens", Raw("GET / HTTP/1.1\r\nHost: " + here + "\r\n\r\n").Contains("<h1>Overlay Clock</h1>"));
Check("status opens", Raw("GET /status HTTP/1.1\r\nHost: " + here + "\r\n\r\n").Contains("time zone:"));
Check("other website refused", Post(Kolkata, "http://evil.example", here).Contains("403") && zone.Description.Contains("own setting"));
Check("no origin refused", Post(Kolkata, null, here).Contains("403") && zone.Description.Contains("own setting"));
Check("website posing as the TV refused", Post(Kolkata, "http://evil.example:8198", "evil.example:8198").Contains("403") && zone.Description.Contains("own setting"));
Check("changing by GET refused", Raw("GET /timezone HTTP/1.1\r\nHost: " + here + "\r\n\r\n").Contains("405"));
Check("set from the page", Post(Kolkata, "http://" + here, here).Contains("200 OK") && zone.Now(winter).ToString("HH:mm") == "17:30");
Check("request arriving in pieces", Raw("POST /timezone HTTP/1.1\r\nHost: " + here + "\r\nOri", "gin: http://" + here + "\r\nContent-Length: 27\r\n\r\nzone=Asia%2F", "Tokyo&offset=540").Contains("200 OK") && zone.Description == "Asia/Tokyo");
Check("nonsense zone refused", Post("zone=%3Cscript%3E&offset=0", "http://" + here, here).Contains("400") && zone.Description == "Asia/Tokyo");
Check("broken requests don't stop it", Raw().Contains("400") && Raw("x\r\n\r\n").Contains("400") && Raw("GET / HTTP/1.1\r\nX: " + new string('a', 9000) + "\r\n\r\n") != null && Post("zone=", "http://" + here, here).Contains("200 OK") && zone.Description.Contains("own setting"));
Directory.Delete(folder, true);
Console.WriteLine("\n" + passed + " of " + (passed + failed) + " passed");
return failed == 0 ? 0 : 1;
