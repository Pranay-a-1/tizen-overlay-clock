using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;

namespace OverlayClock
{
    // A small page to set the time zone from a phone or computer on the same network, because the
    // clock itself never takes focus from the remote:
    //   GET /           the page          GET /status   plain text for troubleshooting
    //   POST /timezone  zone=Europe/Berlin&offset=60, or zone= for the TV's own setting
    internal sealed class SettingsServer
    {
        private const int MaxRequest = 8192;
        private readonly ZoneSetting zone;
        private readonly Func<string> status;
        private readonly Action<string> log;
        private readonly TcpListener listener;

        public SettingsServer(int port, ZoneSetting zone, Func<string> status, Action<string> log)
        {
            this.zone = zone;
            this.status = status;
            this.log = log;
            listener = new TcpListener(IPAddress.Any, port);
        }

        public int Port => ((IPEndPoint)listener.LocalEndpoint).Port;

        public void Start() => listener.Start();

        public void Run()
        {
            while (true)
            {
                try
                {
                    using var client = listener.AcceptTcpClient();
                    client.ReceiveTimeout = client.SendTimeout = 2000;
                    var stream = client.GetStream();
                    var (code, type, body) = Read(stream, out var method, out var path, out var headers, out var text)
                        ? Answer(method, path, headers, text) : ("400 Bad Request", "text/plain", "bad request");
                    var data = Encoding.UTF8.GetBytes(body);
                    var head = "HTTP/1.1 " + code + "\r\nContent-Type: " + type + "; charset=utf-8\r\nConnection: close\r\nX-Frame-Options: DENY\r\nContent-Length: " + data.Length + "\r\n\r\n";
                    stream.Write(Encoding.ASCII.GetBytes(head));
                    stream.Write(data);
                }
                catch (Exception e) when (e is IOException || e is SocketException) { /* a dropped connection */ }
            }
        }

        private (string, string, string) Answer(string method, string path, Dictionary<string, string> headers, string body)
        {
            if (method == "GET" && path == "/") return ("200 OK", "text/html", Page);
            if (method == "GET" && path == "/status") return ("200 OK", "text/plain", status());
            if (path != "/timezone") return ("404 Not Found", "text/plain", "not found");
            if (method != "POST") return ("405 Method Not Allowed", "text/plain", "POST only");
            // Only this page may change the setting, not some other website open on the same phone.
            // The address has to be an IP, so a website can't pose as the TV through its own name.
            headers.TryGetValue("host", out var host);
            headers.TryGetValue("origin", out var origin);
            if (host == null || origin != "http://" + host || !IPAddress.TryParse(host.Split(':')[0], out _)) return ("403 Forbidden", "text/plain", "open the page by the TV's IP address");

            var form = new Dictionary<string, string>();
            foreach (var pair in body.Split('&'))
            {
                var at = pair.IndexOf('=');
                if (at > 0) form[pair.Substring(0, at)] = Uri.UnescapeDataString(pair.Substring(at + 1));
            }
            if (!form.TryGetValue("zone", out var id)) return ("400 Bad Request", "text/plain", "zone is missing");
            try
            {
                if (id == "") zone.Reset();
                else if (!zone.Set(id, form.TryGetValue("offset", out var offset) ? offset : null)) return ("400 Bad Request", "text/plain", "time zone not understood");
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException)
            {
                log("time zone not saved: " + e.Message);
                return ("500 Internal Server Error", "text/plain", "could not save: " + e.Message);
            }
            log("time zone set to " + zone.Description);
            return ("200 OK", "text/plain", zone.Description);
        }

        private static bool Read(Stream stream, out string method, out string path, out Dictionary<string, string> headers, out string body)
        {
            method = path = body = null;
            headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var buffer = new byte[MaxRequest];
            int length = 0, end;
            while ((end = Encoding.ASCII.GetString(buffer, 0, length).IndexOf("\r\n\r\n", StringComparison.Ordinal)) < 0)
                if (!More(stream, buffer, ref length)) return false;
            var lines = Encoding.ASCII.GetString(buffer, 0, end).Split("\r\n");
            var first = lines[0].Split(' ');
            if (first.Length != 3) return false;
            method = first[0];
            path = first[1];
            for (int i = 1; i < lines.Length; i++)
            {
                var at = lines[i].IndexOf(':');
                if (at > 0) headers[lines[i].Substring(0, at)] = lines[i].Substring(at + 1).Trim();
            }
            int wanted = 0;
            if (headers.TryGetValue("content-length", out var l) && (!int.TryParse(l, out wanted) || wanted < 0 || wanted > MaxRequest)) return false;
            while (length < end + 4 + wanted)
                if (!More(stream, buffer, ref length)) return false;
            body = Encoding.UTF8.GetString(buffer, end + 4, wanted);
            return true;
        }

        private static bool More(Stream stream, byte[] buffer, ref int length)
        {
            if (length == buffer.Length) return false;
            var got = stream.Read(buffer, length, buffer.Length - length);
            length += got;
            return got > 0;
        }

        private const string Page = @"<!DOCTYPE html>
<html lang=""en""><head><meta charset=""utf-8""><meta name=""viewport"" content=""width=device-width,initial-scale=1""><title>Overlay Clock</title>
<style>
:root{color-scheme:light dark}
body{font:17px/1.5 system-ui,sans-serif;max-width:32em;margin:0 auto;padding:24px 20px}
button,select{font:inherit;width:100%;padding:12px;margin:6px 0;box-sizing:border-box;border-radius:10px;border:1px solid #888}
#own{background:#1a73e8;border-color:#1a73e8;color:#fff}
pre{white-space:pre-wrap;font-size:13px;opacity:.75}
</style></head><body>
<h1>Overlay Clock</h1>
<p id=""result"" role=""status""></p>
<button id=""own""></button>
<label for=""list"">Or choose a time zone</label>
<select id=""list""></select>
<button id=""set"">Use the chosen time zone</button>
<button id=""tv"">Use the TV's own setting</button>
<pre id=""status""></pre>
<script>
var own = Intl.DateTimeFormat().resolvedOptions().timeZone || 'UTC';
function el(id) { return document.getElementById(id); }
// Minutes ahead of UTC right now, for TVs that don't know the zone by name.
function offset(zone) {
  var d = new Date(); d.setSeconds(0, 0);
  var p = {}; new Intl.DateTimeFormat('en-US', { timeZone: zone, hourCycle: 'h23', year: 'numeric', month: 'numeric', day: 'numeric', hour: 'numeric', minute: 'numeric' })
    .formatToParts(d).forEach(function (x) { p[x.type] = +x.value; });
  return Math.round((Date.UTC(p.year, p.month - 1, p.day, p.hour, p.minute) - d) / 60000);
}
function refresh() { fetch('/status').then(function (r) { return r.text(); }).then(function (t) { el('status').textContent = t; }); }
function send(zone) {
  var body = 'zone=' + encodeURIComponent(zone) + (zone ? '&offset=' + offset(zone) : '');
  fetch('/timezone', { method: 'POST', body: body }).then(function (r) { return r.text().then(function (t) { el('result').textContent = r.ok ? 'Clock set to ' + t : 'Not changed: ' + t; refresh(); }); })
    .catch(function () { el('result').textContent = 'Not changed: the TV did not answer'; });
}
el('own').textContent = 'Use this device\'s time zone (' + own + ')';
var zones = Intl.supportedValuesOf ? Intl.supportedValuesOf('timeZone') : [own];
if (zones.indexOf(own) < 0) zones.unshift(own);
zones.forEach(function (z) { el('list').add(new Option(z, z, false, z === own)); });
el('own').onclick = function () { send(own); };
el('set').onclick = function () { send(el('list').value); };
el('tv').onclick = function () { send(''); };
refresh();
</script></body></html>
";
    }
}
