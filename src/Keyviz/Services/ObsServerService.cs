using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Keyviz.Models;

namespace Keyviz.Services
{
    public sealed record ObsKeycapItem(string Label, string? Glyph, int PressedCount, bool IsModifier, bool IsPressed, string? IconSvg = null);

    public sealed record ObsKeycapGroup(long Id, ObsKeycapItem[] Items);

    public sealed record ObsInputSnapshot(
        string[] PressedKeys,
        string[] PressedMouseButtons,
        int WheelDirection,
        double MouseNormX,
        double MouseNormY,
        string InputMode,
        bool GamepadConnected,
        string GamepadLayout,
        string GamepadName,
        int GamepadSlot,
        string[] GamepadButtons,
        float Lx,
        float Ly,
        float Rx,
        float Ry,
        float Lt,
        float Rt,
        ObsKeycapGroup[] KeycapGroups,
        string MascotTheme,
        string MascotAccent,
        bool MascotShowBadge,
        bool MascotFollowMouse,
        bool MascotGamepadPose,
        bool HasCustomSprites,
        string[] AvailableCustomSprites,
        string[] GameKeysVisible,
        bool GameKeysShowMouse,
        string GameKeysTheme,
        string GameKeysAccent,
        double GameKeysOpacity,
        GameKeysFullLayout GameKeysLayout,
        string GamepadTheme,
        string GamepadAccent,
        bool GamepadFaceColors)
    {
        public static ObsInputSnapshot Empty { get; } = new ObsInputSnapshot(
            Array.Empty<string>(), Array.Empty<string>(), 0, 0.5, 0.5, "keyboard",
            false, "xbox", string.Empty, 0, Array.Empty<string>(), 0, 0, 0, 0, 0, 0,
            Array.Empty<ObsKeycapGroup>(),
            "classic-cat", "#3A86FF", true, true, true, false, Array.Empty<string>(),
            GameKeysSettings.CreateDefaultVisibleKeys().ToArray(), true, "dark", "#3A86FF",
            0.88,
            KeyboardLayout.ComputeGameKeysLayout(GameKeysSettings.CreateDefaultVisibleKeys(), true, true),
            "dark", "#3A86FF", true);
    }

    public sealed class ObsServerService : IDisposable
    {
        private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions
        {
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        };

        private static readonly HashSet<string> AllowedSpriteFiles = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "idle.png", "left.png", "right.png", "both.png",
            "mouse.png", "mouse_left.png", "mouse_right.png", "gamepad.png"
        };

        private sealed class SseClient : IDisposable
        {
            public readonly TcpClient Tcp;
            public readonly Stream Stream;
            public readonly SemaphoreSlim WriteLock = new SemaphoreSlim(1, 1);

            public SseClient(TcpClient tcp, Stream stream)
            {
                Tcp = tcp;
                Stream = stream;
            }

            public void Dispose()
            {
                try { Stream.Dispose(); } catch { }
                try { Tcp.Dispose(); } catch { }
                WriteLock.Dispose();
            }
        }

        private readonly object _stateLock = new object();
        private readonly List<SseClient> _clients = new List<SseClient>();
        private TcpListener? _listener;
        private CancellationTokenSource? _cts;
        private readonly AutoResetEvent _dirtyEvent = new AutoResetEvent(false);

        private string _latestJson = JsonSerializer.Serialize(ObsInputSnapshot.Empty, JsonOpts);
        private Func<ObsInputSnapshot>? _snapshotProvider;
        private string _customSpriteDir = string.Empty;
        private bool _disposed;

        public void SetSnapshotProvider(Func<ObsInputSnapshot>? provider)
        {
            lock (_stateLock) _snapshotProvider = provider;
        }

        private string GetFreshSnapshotJson()
        {
            Func<ObsInputSnapshot>? provider;
            lock (_stateLock) provider = _snapshotProvider;
            if (provider != null)
            {
                try
                {
                    var snap = provider();
                    string fresh = JsonSerializer.Serialize(snap, JsonOpts);
                    lock (_stateLock) _latestJson = fresh;
                    return fresh;
                }
                catch { }
            }
            lock (_stateLock) return _latestJson;
        }

        public bool IsRunning { get; private set; }
        public int ActivePort { get; private set; }
        public string? LastError { get; private set; }
        public int ConnectedClientCount
        {
            get
            {
                lock (_clients) return _clients.Count;
            }
        }

        public event Action<int>? ClientCountChanged;

        public void ApplyConfig(AppConfig config)
        {
            if (_disposed) return;
            lock (_stateLock)
            {
                _customSpriteDir = config.Mascot.CustomSpriteDir ?? string.Empty;
            }

            if (!config.Obs.Enabled)
            {
                Stop();
                return;
            }

            int desiredPort = Math.Clamp(config.Obs.Port, 1024, 65535);
            if (IsRunning && ActivePort == desiredPort)
            {
                return;
            }

            Start(desiredPort);
        }

        public bool Start(int port)
        {
            Stop();
            LastError = null;
            try
            {
                var listener = new TcpListener(IPAddress.Loopback, port);
                listener.Start(32);
                _listener = listener;
                _cts = new CancellationTokenSource();
                ActivePort = port;
                IsRunning = true;

                var token = _cts.Token;
                Task.Run(() => AcceptLoopAsync(listener, token), token);
                Task.Run(() => BroadcastLoopAsync(token), token);
                DiagLog.Write($"OBS server listening on http://127.0.0.1:{port}/");
                return true;
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                IsRunning = false;
                DiagLog.Write($"OBS server start failed on port {port}: {ex.Message}");
                return false;
            }
        }

        public void Stop()
        {
            IsRunning = false;
            ActivePort = 0;

            var cts = _cts;
            _cts = null;
            if (cts != null)
            {
                try { cts.Cancel(); } catch { }
            }

            var listener = _listener;
            _listener = null;
            if (listener != null)
            {
                try { listener.Stop(); } catch { }
            }

            List<SseClient> toClose;
            lock (_clients)
            {
                toClose = new List<SseClient>(_clients);
                _clients.Clear();
            }
            if (toClose.Count > 0)
            {
                // Dispose sockets off the UI thread so stopping OBS never stalls settings clicks
                _ = Task.Run(() =>
                {
                    foreach (var c in toClose) c.Dispose();
                });
                ClientCountChanged?.Invoke(0);
            }

            _dirtyEvent.Set();
            cts?.Dispose();
        }

        public void PublishSnapshot(ObsInputSnapshot snapshot)
        {
            string json = JsonSerializer.Serialize(snapshot, JsonOpts);
            lock (_stateLock)
            {
                _latestJson = json;
            }

            if (IsRunning && ConnectedClientCount > 0)
            {
                _dirtyEvent.Set();
            }
        }

        public string[] GetAvailableCustomSprites()
        {
            string dir;
            lock (_stateLock) dir = _customSpriteDir;
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir)) return Array.Empty<string>();
            var found = new List<string>();
            foreach (var name in AllowedSpriteFiles)
            {
                if (File.Exists(Path.Combine(dir, name)))
                {
                    found.Add(name);
                }
            }
            return found.ToArray();
        }

        private async Task AcceptLoopAsync(TcpListener listener, CancellationToken token)
        {
            while (!token.IsCancellationRequested)
            {
                try
                {
                    var tcp = await listener.AcceptTcpClientAsync(token).ConfigureAwait(false);
                    tcp.NoDelay = true;
                    _ = Task.Run(() => HandleClientAsync(tcp, token), token);
                }
                catch (OperationCanceledException)
                {
                    break;
                }
                catch (ObjectDisposedException)
                {
                    break;
                }
                catch
                {
                    if (token.IsCancellationRequested) break;
                }
            }
        }

        private async Task HandleClientAsync(TcpClient tcp, CancellationToken token)
        {
            bool handedOffToSse = false;
            NetworkStream? stream = null;
            try
            {
                stream = tcp.GetStream();
                stream.ReadTimeout = 5000;
                var buffer = new byte[4096];

                while (!token.IsCancellationRequested)
                {
                    var reqBuilder = new StringBuilder();
                    while (reqBuilder.Length < 16384)
                    {
                        int read = await stream.ReadAsync(buffer, 0, buffer.Length, token).ConfigureAwait(false);
                        if (read <= 0) return;
                        reqBuilder.Append(Encoding.ASCII.GetString(buffer, 0, read));
                        if (reqBuilder.ToString().Contains("\r\n\r\n", StringComparison.Ordinal)) break;
                    }
                    if (reqBuilder.Length == 0) return;

                    string requestText = reqBuilder.ToString();
                    int firstLineEnd = requestText.IndexOf('\n');
                    if (firstLineEnd < 0) firstLineEnd = requestText.Length;
                    string requestLine = requestText.Substring(0, firstLineEnd).Trim();
                    var parts = requestLine.Split(' ');
                    if (parts.Length < 2)
                    {
                        await SendResponseAsync(stream, "400 Bad Request", "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("Bad Request"), closeConnection: true, token).ConfigureAwait(false);
                        return;
                    }

                    bool clientWantsClose = requestText.Contains("Connection: close", StringComparison.OrdinalIgnoreCase);

                    string rawTarget = parts[1];
                    string path = rawTarget;
                    int qIdx = rawTarget.IndexOf('?');
                    if (qIdx >= 0) path = rawTarget.Substring(0, qIdx);
                    path = path.TrimEnd('/').ToLowerInvariant();
                    if (path.Length == 0) path = "/";

                    if (path == "/events")
                    {
                        handedOffToSse = true;
                        await HandleSseClientAsync(tcp, stream, token).ConfigureAwait(false);
                        return;
                    }

                    if (path == "/state")
                    {
                        string json = GetFreshSnapshotJson();
                        await SendResponseAsync(stream, "200 OK", "application/json; charset=utf-8", Encoding.UTF8.GetBytes(json), clientWantsClose, token).ConfigureAwait(false);
                    }
                    else if (path == "/")
                    {
                        await SendResponseAsync(stream, "200 OK", "text/html; charset=utf-8", Encoding.UTF8.GetBytes(BuildIndexHtml(ActivePort)), clientWantsClose, token).ConfigureAwait(false);
                    }
                    else if (path == "/bongo")
                    {
                        await SendResponseAsync(stream, "200 OK", "text/html; charset=utf-8", Encoding.UTF8.GetBytes(BuildBongoHtml()), clientWantsClose, token).ConfigureAwait(false);
                    }
                    else if (path == "/keys")
                    {
                        await SendResponseAsync(stream, "200 OK", "text/html; charset=utf-8", Encoding.UTF8.GetBytes(BuildKeysHtml()), clientWantsClose, token).ConfigureAwait(false);
                    }
                    else if (path == "/gamepad")
                    {
                        await SendResponseAsync(stream, "200 OK", "text/html; charset=utf-8", Encoding.UTF8.GetBytes(BuildGamepadHtml()), clientWantsClose, token).ConfigureAwait(false);
                    }
                    else if (path == "/keycaps")
                    {
                        await SendResponseAsync(stream, "200 OK", "text/html; charset=utf-8", Encoding.UTF8.GetBytes(BuildKeycapsHtml()), clientWantsClose, token).ConfigureAwait(false);
                    }
                    else if (path.StartsWith("/custom-sprite/", StringComparison.Ordinal))
                    {
                        bool served = false;
                        string fileName = path.Substring("/custom-sprite/".Length);
                        if (AllowedSpriteFiles.Contains(fileName))
                        {
                            string dir;
                            lock (_stateLock) dir = _customSpriteDir;
                            if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
                            {
                                string fullPath = Path.Combine(dir, fileName);
                                if (File.Exists(fullPath))
                                {
                                    byte[] bytes = await File.ReadAllBytesAsync(fullPath, token).ConfigureAwait(false);
                                    await SendResponseAsync(stream, "200 OK", "image/png", bytes, clientWantsClose, token).ConfigureAwait(false);
                                    served = true;
                                }
                            }
                        }
                        if (!served)
                        {
                            await SendResponseAsync(stream, "404 Not Found", "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("Sprite not found"), clientWantsClose, token).ConfigureAwait(false);
                        }
                    }
                    else
                    {
                        await SendResponseAsync(stream, "404 Not Found", "text/plain; charset=utf-8", Encoding.UTF8.GetBytes("Not Found"), clientWantsClose, token).ConfigureAwait(false);
                    }

                    if (clientWantsClose) return;
                }
            }
            catch (IOException)
            {
                // Normal keep-alive disconnect by client
            }
            catch (OperationCanceledException)
            {
                // Normal shutdown
            }
            catch (Exception ex)
            {
                LastError = ex.Message;
                DiagLog.Write($"OBS HandleClient error: {ex.GetType().Name}: {ex.Message}");
            }
            finally
            {
                if (!handedOffToSse)
                {
                    try { tcp.Client?.Shutdown(SocketShutdown.Send); } catch { }
                    try { stream?.Dispose(); } catch { }
                    try { tcp.Dispose(); } catch { }
                }
            }
        }

        private async Task HandleSseClientAsync(TcpClient tcp, Stream stream, CancellationToken token)
        {
            var header = Encoding.ASCII.GetBytes(
                "HTTP/1.1 200 OK\r\n" +
                "Content-Type: text/event-stream; charset=utf-8\r\n" +
                "Cache-Control: no-cache\r\n" +
                "Connection: keep-alive\r\n" +
                "Access-Control-Allow-Origin: *\r\n" +
                "\r\n");

            await stream.WriteAsync(header, 0, header.Length, token).ConfigureAwait(false);

            string initJson = GetFreshSnapshotJson();
            var initFrame = Encoding.UTF8.GetBytes($"data: {initJson}\n\n");
            await stream.WriteAsync(initFrame, 0, initFrame.Length, token).ConfigureAwait(false);
            await stream.FlushAsync(token).ConfigureAwait(false);

            var client = new SseClient(tcp, stream);
            int count;
            lock (_clients)
            {
                _clients.Add(client);
                count = _clients.Count;
            }
            ClientCountChanged?.Invoke(count);
        }

        private async Task BroadcastLoopAsync(CancellationToken token)
        {
            string lastSent = string.Empty;
            long lastPingMs = Environment.TickCount64;

            while (!token.IsCancellationRequested)
            {
                // Wait up to 100ms for dirty event so keepalive pings fire accurately
                _dirtyEvent.WaitOne(100);
                if (token.IsCancellationRequested) break;

                long now = Environment.TickCount64;
                string json;
                lock (_stateLock) json = _latestJson;

                bool hasUpdate = !string.Equals(json, lastSent, StringComparison.Ordinal);
                bool needPing = now - lastPingMs >= 15000;

                if (!hasUpdate && !needPing) continue;
                if (ConnectedClientCount == 0)
                {
                    lastPingMs = now;
                    continue;
                }

                byte[] payload;
                if (hasUpdate)
                {
                    payload = Encoding.UTF8.GetBytes($"data: {json}\n\n");
                    lastSent = json;
                }
                else
                {
                    payload = Encoding.ASCII.GetBytes(": ping\n\n");
                }
                lastPingMs = now;

                List<SseClient> snapshot;
                lock (_clients) snapshot = new List<SseClient>(_clients);

                List<SseClient>? dead = null;
                foreach (var c in snapshot)
                {
                    bool ok = await TryWriteToClientAsync(c, payload, token).ConfigureAwait(false);
                    if (!ok)
                    {
                        dead ??= new List<SseClient>();
                        dead.Add(c);
                    }
                }

                if (dead != null)
                {
                    int remaining;
                    lock (_clients)
                    {
                        foreach (var d in dead)
                        {
                            _clients.Remove(d);
                            d.Dispose();
                        }
                        remaining = _clients.Count;
                    }
                    ClientCountChanged?.Invoke(remaining);
                }

                // Cap broadcast frequency at ~60Hz
                if (hasUpdate)
                {
                    await Task.Delay(16, token).ConfigureAwait(false);
                }
            }
        }

        private static async Task<bool> TryWriteToClientAsync(SseClient c, byte[] data, CancellationToken token)
        {
            if (!await c.WriteLock.WaitAsync(150, token).ConfigureAwait(false)) return false;
            try
            {
                await c.Stream.WriteAsync(data, 0, data.Length, token).ConfigureAwait(false);
                await c.Stream.FlushAsync(token).ConfigureAwait(false);
                return true;
            }
            catch
            {
                return false;
            }
            finally
            {
                c.WriteLock.Release();
            }
        }

        private static async Task SendResponseAsync(Stream stream, string status, string contentType, byte[] body, bool closeConnection, CancellationToken token)
        {
            string headers =
                $"HTTP/1.1 {status}\r\n" +
                $"Content-Type: {contentType}\r\n" +
                $"Content-Length: {body.Length}\r\n" +
                "Cache-Control: no-cache\r\n" +
                "Access-Control-Allow-Origin: *\r\n" +
                $"Connection: {(closeConnection ? "close" : "keep-alive")}\r\n" +
                "\r\n";
            var headerBytes = Encoding.ASCII.GetBytes(headers);
            await stream.WriteAsync(headerBytes, 0, headerBytes.Length, token).ConfigureAwait(false);
            await stream.WriteAsync(body, 0, body.Length, token).ConfigureAwait(false);
            await stream.FlushAsync(token).ConfigureAwait(false);
        }

        private static string BuildIndexHtml(int port) => $@"<!DOCTYPE html>
<html lang=""zh-CN"">
<head>
<meta charset=""utf-8"">
<title>Keyviz OBS Browser Sources</title>
<style>
  body {{ margin:0; padding:32px; background:#0c0e14; color:#f1f5f9; font-family:'Segoe UI',system-ui,sans-serif; }}
  h1 {{ margin:0 0 6px; font-size:22px; }}
  p {{ color:#94a3b8; margin:0 0 24px; font-size:13px; }}
  .grid {{ display:grid; grid-template-columns:repeat(auto-fit,minmax(280px,1fr)); gap:14px; max-width:920px; }}
  .card {{ background:#151924; border:1px solid #ffffff1a; border-radius:12px; padding:16px; }}
  .card h2 {{ margin:0 0 6px; font-size:15px; }}
  .meta {{ color:#64748b; font-size:12px; margin-bottom:10px; }}
  code {{ display:block; background:#0e1119; padding:8px 10px; border-radius:8px; color:#60a5fa; font-size:12px; word-break:break-all; }}
  a {{ color:#38bdf8; text-decoration:none; font-size:12px; display:inline-block; margin-top:8px; }}
</style>
</head>
<body>
  <h1>Keyviz Native · OBS 浏览器源</h1>
  <p>在 OBS 中添加「浏览器源」，填入以下地址即可获得纯透明背景叠加层（主机屏幕可完全不显示）。</p>
  <div class=""grid"">
    <div class=""card""><h2>🐱 卡通人物敲键盘 (Bongo Cat)</h2><div class=""meta"">推荐尺寸：320 × 240</div><code>http://127.0.0.1:{port}/bongo</code><a href=""/bongo"" target=""_blank"">预览 ↗</a></div>
    <div class=""card""><h2>🎯 游戏键位 + 鼠标轮廓</h2><div class=""meta"">推荐尺寸：480 × 240</div><code>http://127.0.0.1:{port}/keys</code><a href=""/keys"" target=""_blank"">预览 ↗</a></div>
    <div class=""card""><h2>🎮 手柄轮廓</h2><div class=""meta"">推荐尺寸：360 × 240</div><code>http://127.0.0.1:{port}/gamepad</code><a href=""/gamepad"" target=""_blank"">预览 ↗</a></div>
    <div class=""card""><h2>⌨ 键帽弹幕流</h2><div class=""meta"">推荐尺寸：640 × 140</div><code>http://127.0.0.1:{port}/keycaps</code><a href=""/keycaps"" target=""_blank"">预览 ↗</a></div>
  </div>
</body>
</html>";

        private static string BuildBongoHtml() => @"<!DOCTYPE html>
<html><head><meta charset=""utf-8""><meta name=""color-scheme"" content=""light""><title>Keyviz Bongo Cat</title>
<style>
  html, body { margin:0; padding:0; width:100%; height:100%; background:transparent !important; overflow:hidden; display:flex; align-items:center; justify-content:center; }
  svg, img { width:100%; height:100%; object-fit:contain; }
  .badge { position:fixed; top:8px; left:10px; background:rgba(16,21,32,.9); color:#fff; border:1.5px solid #3A86FF; border-radius:8px; padding:2px 9px; font:700 12px Consolas,system-ui,sans-serif; display:none; }
</style></head>
<body>
<img id=""sprite"" style=""display:none"" alt=""mascot""/>
<svg id=""scene"" viewBox=""0 0 280 212"" xmlns=""http://www.w3.org/2000/svg"">
  <defs><clipPath id=""boxClip""><rect x=""0"" y=""0"" width=""280"" height=""212"" rx=""12""/></clipPath></defs>
  <g clip-path=""url(#boxClip)"">
    <g id=""CharacterGroup"">
      <path fill=""#FFBC86"" stroke=""#392E40"" stroke-width=""3"" d=""M 197,114 C 250,133 260,96 245,84 C 237,78 237,70 244,66 C 263,56 285,101 254,125 L 202,132 Z""/>
      <path fill=""none"" stroke=""#FFF0D7"" stroke-width=""7"" d=""M 241,80 Q 244,74 258,72""/>
      <path id=""CatBodyPath"" fill=""var(--fur)"" stroke=""var(--stroke)"" stroke-width=""3.6"" d=""M 66,123 Q 45,94 68,58 L 74,19 Q 76,6 87,13 L 117,30 Q 139,24 163,30 L 194,12 Q 205,6 207,21 L 212,58 Q 236,94 214,123 Z""/>
      <path id=""LeftEarInner"" fill=""var(--inner)"" d=""M 82,47 L 84,23 Q 84,20 88,23 L 105,34 Z""/>
      <path id=""RightEarInner"" fill=""var(--inner)"" d=""M 175,34 L 192,23 Q 196,20 196,24 L 198,47 Z""/>
      <path fill=""#FFAF77"" opacity="".82"" d=""M 119,30 Q 127,59 132,29 M 134,28 Q 141,68 148,28 M 151,29 Q 155,58 163,31""/>
      <path fill=""#AB8193"" opacity="".18"" d=""M 64,72 Q 68,113 104,114 L 178,114 Q 215,110 216,72 Q 233,102 210,122 L 70,122 Q 48,98 64,72""/>
      <g id=""ShibaMarksGroup"">
        <path fill=""#FFF0D8"" d=""M 66,86 Q 96,108 120,86 Q 140,69 160,86 Q 184,108 214,86 Q 223,111 208,120 H 72 Q 58,108 66,86""/>
        <path fill=""none"" stroke=""#FFF0D8"" stroke-width=""6"" stroke-linecap=""round"" d=""M 96,58 L 108,54 M 172,54 L 184,58""/>
      </g>
      <g id=""CyberHeadsetGroup"">
        <path fill=""none"" stroke=""#10162C"" stroke-width=""12"" d=""M 58,83 C 54,-12 226,-12 222,83""/>
        <path id=""HeadsetGlowArc"" fill=""none"" stroke=""var(--accent)"" stroke-width=""3"" d=""M 58,83 C 54,-12 226,-12 222,83""/>
        <path fill=""none"" stroke=""#7084A7"" stroke-width=""19"" stroke-linecap=""round"" d=""M 54,67 V 88 M 226,67 V 88""/>
      </g>
      <path fill=""none"" stroke=""#FF91A7"" stroke-width=""9"" stroke-linecap=""round"" opacity="".75"" d=""M 85,90 L 96,90 M 184,90 L 195,90""/>
      <path fill=""none"" stroke=""#493B50"" stroke-width=""2.4"" d=""M 76,82 L 50,77 M 75,91 L 49,94 M 204,82 L 230,77 M 205,91 L 231,94""/>
      <g id=""EyesOpenGroup"">
        <ellipse id=""LeftEyeOpen"" fill=""var(--ink)"" cx=""103.5"" cy=""75"" rx=""7.5"" ry=""9""/>
        <ellipse id=""RightEyeOpen"" fill=""var(--ink)"" cx=""176.5"" cy=""75"" rx=""7.5"" ry=""9""/>
        <path fill=""none"" stroke=""White"" stroke-width=""5"" stroke-linecap=""round"" d=""M 100,71 h 1 M 173,71 h 1""/>
        <path fill=""none"" stroke=""#FFCEAC"" stroke-width=""2.5"" d=""M 106,79 h 1 M 179,79 h 1""/>
      </g>
      <g id=""EyesBlinkGroup"">
        <path id=""LeftEyeBlink"" fill=""none"" stroke=""var(--ink)"" stroke-width=""3"" d=""M 96,77 Q 103,82 111,77""/>
        <path id=""RightEyeBlink"" fill=""none"" stroke=""var(--ink)"" stroke-width=""3"" d=""M 169,77 Q 177,82 184,77""/>
      </g>
      <g id=""EyesHappyGroup"">
        <path id=""LeftEyeHappy"" fill=""none"" stroke=""var(--ink)"" stroke-width=""4"" stroke-linecap=""round"" d=""M 95,78 Q 103,63 112,78""/>
        <path id=""RightEyeHappy"" fill=""none"" stroke=""var(--ink)"" stroke-width=""4"" stroke-linecap=""round"" d=""M 168,78 Q 177,63 185,78""/>
      </g>
      <path fill=""#DD798A"" d=""M 135,80 Q 140,78 145,80 Q 140,90 135,80""/>
      <path id=""MouthPath"" fill=""none"" stroke=""var(--ink)"" stroke-width=""2.8"" stroke-linecap=""round"" d=""M 128,87 Q 132,95 140,86 Q 148,95 152,87""/>
    </g>
    <path id=""DeskSurface"" fill=""var(--desk)"" stroke=""var(--stroke)"" stroke-width=""3"" d=""M 20,109 H 260 Q 270,109 271,120 L 277,191 Q 279,206 265,206 H 15 Q 1,206 3,191 L 9,120 Q 10,109 20,109 Z""/>
    <path id=""DeskRgbLine"" fill=""none"" stroke=""var(--accent)"" stroke-width=""3"" d=""M 14,202 H 266""/>
    <g id=""KeyboardMouseProps"">
      <path id=""MousePadShape"" fill=""var(--pad)"" d=""M 23,125 H 55 Q 65,125 65,135 V 181 Q 65,193 53,193 H 21 Q 11,193 12,181 L 15,136 Q 16,125 23,125 Z""/>
      <g id=""MiniMouseGroup"">
        <g id=""MouseShell"" transform=""rotate(180 38 162)"">
          <path fill=""#525E82"" stroke=""#302D40"" stroke-width=""2.2"" d=""M 21,156 C 21,132 55,132 55,156 V 168 C 55,191 21,191 21,168 Z""/>
          <path id=""MiniMouseLmb"" d=""M 23,162 V 156 Q 23,142 37,141 V 162 Z""/>
          <path id=""MiniMouseRmb"" d=""M 53,162 V 156 Q 53,142 39,141 V 162 Z""/>
          <path fill=""none"" stroke=""#27283A"" stroke-width=""5"" stroke-linecap=""round"" d=""M 38,147 V 157""/>
          <path id=""wheel"" fill=""none"" stroke=""#ACB5D6"" stroke-width=""2.5"" stroke-linecap=""round"" d=""M 38,148 V 156""/>
        </g>
      </g>
      <g id=""KeyboardProp"" transform=""rotate(180 167.5 158)"">
        <path fill=""#39394F"" stroke=""#272536"" stroke-width=""2"" d=""M 78,116 H 257 Q 267,116 267,126 V 189 Q 267,200 257,200 H 78 Q 68,200 68,189 V 126 Q 68,116 78,116 Z""/>
        <g id=""KeyDeck""/>
      </g>
    </g>
    <g id=""MouseArmGroup"">
      <line id=""mouseOutline"" x1=""70"" y1=""107"" x2=""38"" y2=""146"" stroke=""var(--stroke)"" stroke-width=""30"" stroke-linecap=""round""/>
      <line id=""mouseFur"" x1=""70"" y1=""107"" x2=""38"" y2=""146"" stroke=""var(--fur)"" stroke-width=""24"" stroke-linecap=""round""/>
      <g id=""mouseGrip"" fill=""var(--fur)"" stroke=""var(--stroke)"" stroke-width=""2.6"" stroke-linecap=""round"">
        <path d=""M 26,140 C 16,159 59,159 50,140""/>
        <path id=""rightToe"" d=""M 24,146 C 22,161 37,164 38,150""/>
        <path id=""leftToe"" d=""M 38,150 C 39,164 54,161 52,146""/>
      </g>
    </g>
    <g id=""KeyboardArm"">
      <line id=""ArmOutline"" fill=""none"" stroke=""var(--stroke)"" stroke-width=""26"" stroke-linecap=""round"" x1=""207"" y1=""106"" x2=""211"" y2=""107""/>
      <line id=""ArmFur"" fill=""none"" stroke=""var(--fur)"" stroke-width=""20"" stroke-linecap=""round"" x1=""207"" y1=""106"" x2=""211"" y2=""107""/>
      <g id=""paw"">
        <path id=""PawFill"" fill=""var(--fur)"" stroke=""var(--stroke)"" stroke-width=""2.7"" stroke-linecap=""round"" d=""M -13,-4 C -17,15 16,15 13,-4 Q 12,-13 2,-12""/>
        <path fill=""none"" stroke=""#C38791"" stroke-width=""2.2"" stroke-linecap=""round"" d=""M -5,8 L -5,4 M 4,8 L 4,4""/>
      </g>
    </g>
    <g id=""gpProps"" style=""display:none"">
      <path d=""M92,136 C98,125 112,126 140,126 C168,126 182,125 188,136 L198,170 C200,180 187,184 180,176 L166,160 L114,160 L100,176 C93,184 80,180 82,170 Z"" fill=""#1e293b"" stroke=""#0f172a"" stroke-width=""2.4""/>
      <circle id=""gpL"" cx=""113"" cy=""144"" r=""9"" fill=""#334155""/>
      <circle id=""gpR"" cx=""167"" cy=""144"" r=""9"" fill=""#334155""/>
    </g>
  </g>
</svg>
<div id=""badge"" class=""badge""></div>
<script>
const params = new URLSearchParams(location.search);
const leftKeys = new Set(['Escape','BackQuote','Tab','CapsLock','ShiftLeft','ControlLeft','MetaLeft','Alt','F1','F2','F3','F4','F5','Num1','Num2','Num3','Num4','Num5','KeyQ','KeyW','KeyE','KeyR','KeyT','KeyA','KeyS','KeyD','KeyF','KeyG','KeyZ','KeyX','KeyC','KeyV','KeyB','Space']);
const byId = id => document.getElementById(id);
const show = (id, yes) => byId(id).style.display = yes ? 'block' : 'none';
const translate = (id,x,y) => byId(id).setAttribute('transform','translate('+x+','+y+')');
const tiles = new Map();
for (const key of __LAYOUT__) {
  const rect = document.createElementNS('http://www.w3.org/2000/svg','rect');
  const text = document.createElementNS('http://www.w3.org/2000/svg','text');
  for (const [prop,value] of Object.entries({x:key.x,y:key.y,width:key.width,height:13,rx:2}))
    rect.setAttribute(prop,value);
  text.setAttribute('x', key.x+key.width/2);
  text.setAttribute('y', key.y+6.5+key.fontSize*.34);
  text.setAttribute('text-anchor','middle');
  text.style.font = 'bold '+key.fontSize+'px Segoe UI, sans-serif';
  text.textContent = key.label;
  byId('KeyDeck').append(rect,text);
  tiles.set(key.id,{rect,text,key});
}
let x=211, y=107, tx=x, ty=y, mx=0, my=0, mouseX=0, mouseY=0;
let lastTime=performance.now(), held=new Set(), downUntil=0, mouseDown=false, gamepad=false;
let leftPress=0, rightPress=0, leftDown=false, rightDown=false, leftUntil=0, rightUntil=0;
let nextBlink=lastTime+3300, blinkEnd=0;
function animate(now) {
  requestAnimationFrame(animate);
  const down = held.size > 0 || now < downUntil;
  const blend = 1-Math.exp(-Math.min(64,now-lastTime)/(down?32:62));
  lastTime = now;
  if (now >= nextBlink) { blinkEnd=now+130; nextBlink=now+3300+Math.random()*1800; }
  const happy = !gamepad && (down || mouseDown);
  show('EyesHappyGroup',happy);
  show('EyesBlinkGroup',!happy && now < blinkEnd);
  show('EyesOpenGroup',!happy && now >= blinkEnd);
  if (gamepad) { translate('CharacterGroup',0,0); return; }
  x += ((down ? tx : 211)-x)*blend;
  y += ((down ? ty : 107)-y)*blend;
  mx += (mouseX-mx)*blend;
  my += (mouseY-my)*blend;
  for (const arm of [byId('ArmOutline'),byId('ArmFur')]) {
    arm.setAttribute('x1',Math.min(207,Math.max(136,x+28)));
    arm.setAttribute('x2',x);
    arm.setAttribute('y2',y);
  }
  translate('paw',x,y);
  translate('CharacterGroup',(x-211)*.034,(y-107)*.058);
  const angle = Math.atan2(32-mx,39+my)*120/Math.PI;
  const grip = 'translate('+mx+','+my+') rotate('+angle+' 38 149)';
  byId('MiniMouseGroup').setAttribute('transform',grip);
  byId('mouseGrip').setAttribute('transform',grip);
  for (const arm of [byId('mouseOutline'), byId('mouseFur')]) {
    arm.setAttribute('x2',38+mx);
    arm.setAttribute('y2',146+my);
  }
  leftPress += ((leftDown || now < leftUntil ? 4 : 0)-leftPress)*blend;
  rightPress += ((rightDown || now < rightUntil ? 4 : 0)-rightPress)*blend;
  translate('leftToe',0,leftPress);
  translate('rightToe',0,rightPress);
}
function render(s) {
  const theme = params.get('theme') || s.mascotTheme || 'classic-cat';
  const accent = params.get('accent') || s.mascotAccent || '#3A86FF';
  const cyber = theme==='cyber-cat', shiba = theme==='shiba';
  const style = byId('scene').style;
  style.setProperty('--accent',accent);
  style.setProperty('--fur',cyber?'#282e3e':shiba?'#e89f52':'#fff6e7');
  style.setProperty('--stroke',cyber?'#0f172a':shiba?'#4a2e1b':'#362d40');
  style.setProperty('--ink',cyber?'#f1f5f9':'var(--stroke)');
  style.setProperty('--inner',cyber?accent:shiba?'#ffd9b8':'#ffb3c6');
  style.setProperty('--desk',cyber?'#161b28':shiba?'#f8f1e5':'#d8def2');
  style.setProperty('--pad',cyber?'#252c3f':shiba?'#dfd1be':'#c9cfd8');
  show('CyberHeadsetGroup',cyber);
  show('DeskRgbLine',cyber);
  show('ShibaMarksGroup',shiba);
  gamepad = s.mascotGamepadPose && s.inputMode==='gamepad' && s.gamepadConnected;
  const keys = gamepad ? [] : (s.pressedKeys||[]).filter(k=>!['Left','Right','Middle','Back','Forward','Drag','ScrollUp','ScrollDown'].includes(k) && !k.startsWith('Gamepad_'));
  const mBtns = s.pressedMouseButtons||[];
  leftDown = mBtns.includes('Left');
  rightDown = mBtns.includes('Right');
  if (leftDown) leftUntil = performance.now()+100;
  if (rightDown) rightUntil = performance.now()+100;
  mouseDown = mBtns.length > 0 || !!s.wheelDirection;
  mouseX = s.mascotFollowMouse ? ((s.mouseNormX??.5)-.5)*12 : 0;
  mouseY = s.mascotFollowMouse ? ((s.mouseNormY??.5)-.5)*11 : 0;
  const idle = cyber?'#334155':shiba?'#ebdfce':'#e9edf3';
  const target = keys.find(k=>!held.has(k) && tiles.has(k)) || keys.find(k=>tiles.has(k));
  if (target) {
    const {key} = tiles.get(target);
    const rotation = byId('KeyboardProp').transform.baseVal.getItem(0).matrix;
    const edge = new DOMPoint(key.x+key.width/2,key.y+13).matrixTransform(rotation);
    tx=edge.x;
    ty=edge.y-11;
  } else if(keys.length) { tx=211; ty=107; }
  held = new Set(keys);
  if (keys.length) downUntil=performance.now()+95;
  for (const [id,{rect,text}] of tiles) {
    rect.setAttribute('fill',held.has(id)?accent:idle);
    text.setAttribute('fill',held.has(id)||cyber?'white':'#191950');
  }
  const available = new Set(s.availableCustomSprites||[]);
  const custom = s.hasCustomSprites && available.has('idle.png');
  show('sprite',custom);
  show('scene',!custom);
  if (custom) {
    const hands = new Set(keys.map(k=>leftKeys.has(k)));
    const poses = gamepad ? ['gamepad'] : keys.length ? [hands.size>1?'both':'',leftKeys.has(keys[0])?'left':'right'] :
      mouseDown ? [mBtns.includes('Left')?'mouse_left':'mouse_right','mouse'] : [];
    const pick = poses.map(p=>p+'.png').find(p=>available.has(p)) || 'idle.png';
    if (!byId('sprite').src.endsWith('/'+pick)) byId('sprite').src='/custom-sprite/'+pick;
  }
  show('KeyboardMouseProps',!gamepad);
  show('KeyboardArm',!gamepad);
  show('MouseArmGroup',!gamepad);
  show('gpProps',gamepad);
  byId('wheel').setAttribute('stroke',mBtns.includes('Middle')||s.wheelDirection?accent:'#ACB5D6');
  byId('MiniMouseLmb').setAttribute('fill',mBtns.includes('Left')?accent:idle);
  byId('MiniMouseRmb').setAttribute('fill',mBtns.includes('Right')?accent:idle);
  const gp = s.gamepadButtons||[];
  byId('gpL').setAttribute('fill',gp.some(k=>/^(DPad|L)/.test(k))?accent:idle);
  byId('gpR').setAttribute('fill',gp.some(k=>/^(South|West|North|East|R)/.test(k))?accent:idle);
  const parts = gamepad ? gp : keys.map(k=>tiles.get(k)?.key.label||k).concat(mBtns.map(b=>b==='Left'?'LMB':b==='Right'?'RMB':b));
  show('badge',s.mascotShowBadge && parts.length);
  byId('badge').style.borderColor=accent;
  byId('badge').textContent=parts.slice(0,3).join(' + ');
}
render({});
requestAnimationFrame(animate);
const es = new EventSource('/events');
es.onmessage = e => { try { render(JSON.parse(e.data)); } catch {} };
</script></body></html>".Replace("__LAYOUT__", JsonSerializer.Serialize(MascotKeyboard.Keys, JsonOpts));

        private static string BuildKeysHtml() => @"<!DOCTYPE html>
<html><head><meta charset=""utf-8""><meta name=""color-scheme"" content=""light""><title>Keyviz Game Keys</title>
<style>
  html,body{margin:0;padding:4px;background:transparent !important;overflow:hidden;font-family:'Segoe UI Variable Text','Segoe UI','Microsoft YaHei UI',system-ui,sans-serif;user-select:none;-webkit-font-smoothing:antialiased;}
  .frame{display:inline-flex;align-items:flex-end;padding:8px;border-radius:12px;border:1px solid rgba(255,255,255,.28);background:rgba(16,18,24,.82);box-sizing:border-box;}
  .frame.light{background:rgba(245,247,250,.84);border-color:rgba(0,0,0,.37);}
  .blocks{display:flex;align-items:flex-end;}
  .block{position:relative;flex-shrink:0;}
  .block + .block{margin-left:12px;}
  .k{position:absolute;box-sizing:border-box;border-radius:5px;border:1px solid rgba(255,255,255,.31);background:rgba(40,44,54,.75);color:rgba(241,245,249,.93);display:flex;align-items:center;justify-content:center;font-weight:700;line-height:1;transition:background .06s,border-color .06s,color .06s;}
  .frame.light .k{border-color:rgba(100,116,139,.43);background:rgba(226,232,240,.88);color:#1e293b;}
  .k.on{color:#fff !important;border-color:rgba(255,255,255,.86) !important;}
  .mouseWrap{width:72px;height:114px;flex-shrink:0;margin-left:10px;align-self:center;display:flex;align-items:center;justify-content:center;}
  .mouseWrap svg{width:72px;height:114px;display:block;overflow:visible;}
</style></head>
<body>
<div id=""frame"" class=""frame"">
  <div id=""blocks"" class=""blocks""></div>
  <div id=""mouseWrap"" class=""mouseWrap"">
    <svg viewBox=""0 0 76 118"" xmlns=""http://www.w3.org/2000/svg"">
      <path id=""mBody"" d=""M 38,4 C 58,4 70,18 70,42 L 70,74 C 70,98 57,114 38,114 C 19,114 6,98 6,74 L 6,42 C 6,18 18,4 38,4 Z"" fill=""rgba(30,35,46,.81)"" stroke=""rgba(255,255,255,.31)"" stroke-width=""1.5""/>
      <rect id=""mFwd"" x=""1"" y=""48"" width=""6"" height=""15"" rx=""2.2"" fill=""rgba(42,48,62,.76)"" stroke=""rgba(255,255,255,.31)"" stroke-width=""0.9""/>
      <rect id=""mBack"" x=""1"" y=""66"" width=""6"" height=""15"" rx=""2.2"" fill=""rgba(42,48,62,.76)"" stroke=""rgba(255,255,255,.31)"" stroke-width=""0.9""/>
      <path id=""mLmb"" d=""M 36,6 C 19,6 8,19 8,41 L 8,48 L 36,48 Z"" fill=""rgba(42,48,62,.76)""/>
      <path id=""mRmb"" d=""M 40,6 C 57,6 68,19 68,41 L 68,48 L 40,48 Z"" fill=""rgba(42,48,62,.76)""/>
      <line id=""mHSeam"" x1=""8"" y1=""48.5"" x2=""68"" y2=""48.5"" stroke=""rgba(255,255,255,.31)"" stroke-width=""1.1""/>
      <line id=""mVSeam"" x1=""38"" y1=""6"" x2=""38"" y2=""48.5"" stroke=""rgba(255,255,255,.31)"" stroke-width=""1.1""/>
      <text id=""mLmbTxt"" x=""21"" y=""36"" font-size=""11"" font-weight=""700"" fill=""rgba(241,245,249,.93)"" text-anchor=""middle"">L</text>
      <text id=""mRmbTxt"" x=""55"" y=""36"" font-size=""11"" font-weight=""700"" fill=""rgba(241,245,249,.93)"" text-anchor=""middle"">R</text>
      <text id=""mUp"" x=""38"" y=""15"" font-size=""7"" font-weight=""700"" fill=""rgba(255,255,255,.28)"" text-anchor=""middle"">▲</text>
      <rect id=""mWheel"" x=""33"" y=""18"" width=""10"" height=""21"" rx=""5"" fill=""rgba(18,22,32,.88)"" stroke=""rgba(255,255,255,.31)"" stroke-width=""1.1""/>
      <text id=""mDown"" x=""38"" y=""46"" font-size=""7"" font-weight=""700"" fill=""rgba(255,255,255,.28)"" text-anchor=""middle"">▼</text>
      <path id=""mPalm"" d=""M 27,86 Q 38,93 49,86"" fill=""none"" stroke=""rgba(255,255,255,.22)"" stroke-width=""1.4"" stroke-linecap=""round""/>
    </svg>
  </div>
</div>
<script>
let lastLayoutSig = '';
const keyEls = new Map();
function buildLayout(layout) {
  const blocksEl = document.getElementById('blocks');
  blocksEl.innerHTML = '';
  keyEls.clear();
  const blocks = (layout && layout.blocks) ? layout.blocks : [];
  blocks.forEach(b => {
    const bd = document.createElement('div');
    bd.className = 'block';
    bd.style.width = b.width + 'px';
    bd.style.height = b.height + 'px';
    (b.keys || []).forEach(k => {
      const el = document.createElement('div');
      el.className = 'k';
      el.style.left = k.left + 'px';
      el.style.top = k.top + 'px';
      el.style.width = k.width + 'px';
      el.style.height = k.height + 'px';
      el.style.fontSize = k.fontSize + 'px';
      el.textContent = k.label;
      bd.appendChild(el);
      keyEls.set(k.id, el);
    });
    blocksEl.appendChild(bd);
  });
  blocksEl.style.display = blocks.length > 0 ? 'flex' : 'none';
}
const es = new EventSource('/events');
es.onmessage = e => {
  const s = JSON.parse(e.data);
  const frame = document.getElementById('frame');
  const isLight = (s.gameKeysTheme || 'dark').toLowerCase() === 'light';
  const accent = s.gameKeysAccent || '#3A86FF';
  frame.className = isLight ? 'frame light' : 'frame';
  frame.style.opacity = (s.gameKeysOpacity ?? 0.88);
  const layout = s.gameKeysLayout;
  const sig = JSON.stringify(layout);
  if (sig !== lastLayoutSig) { lastLayoutSig = sig; buildLayout(layout); }
  const pressed = new Set(s.pressedKeys || []);
  keyEls.forEach((el, id) => {
    const on = pressed.has(id);
    el.classList.toggle('on', on);
    el.style.background = on ? accent : '';
  });
  const mw = document.getElementById('mouseWrap');
  mw.style.display = (layout && layout.showMouse) ? 'flex' : 'none';
  mw.style.marginLeft = keyEls.size > 0 ? '10px' : '0';
  if (layout && layout.showMouse) {
    const mPressed = new Set(s.pressedMouseButtons || []);
    const idleZone = isLight ? 'rgba(230,235,242,.82)' : 'rgba(42,48,62,.76)';
    const idleBorder = isLight ? 'rgba(100,116,139,.43)' : 'rgba(255,255,255,.31)';
    const idleFg = isLight ? '#1e293b' : 'rgba(241,245,249,.93)';
    const idleWheel = isLight ? 'rgba(180,192,208,.86)' : 'rgba(18,22,32,.88)';
    const idleChev = isLight ? 'rgba(30,41,59,.31)' : 'rgba(255,255,255,.28)';
    document.getElementById('mBody').setAttribute('fill', isLight ? 'rgba(219,226,236,.86)' : 'rgba(30,35,46,.81)');
    document.getElementById('mBody').setAttribute('stroke', idleBorder);
    document.getElementById('mHSeam').setAttribute('stroke', idleBorder);
    document.getElementById('mVSeam').setAttribute('stroke', idleBorder);
    document.getElementById('mPalm').setAttribute('stroke', isLight ? 'rgba(30,41,59,.22)' : 'rgba(255,255,255,.22)');
    const lmbOn = layout.showLmb && mPressed.has('Left');
    const rmbOn = layout.showRmb && mPressed.has('Right');
    const whlOn = layout.showScr && (mPressed.has('Middle') || s.wheelDirection !== 0);
    const fwdOn = layout.showMb5 && mPressed.has('Forward');
    const backOn = layout.showMb4 && mPressed.has('Back');
    document.getElementById('mLmb').style.opacity = layout.showLmb ? '1' : '0.25';
    document.getElementById('mLmb').setAttribute('fill', lmbOn ? accent : idleZone);
    document.getElementById('mLmbTxt').style.opacity = layout.showLmb ? '1' : '0.25';
    document.getElementById('mLmbTxt').setAttribute('fill', lmbOn ? '#fff' : idleFg);
    document.getElementById('mRmb').style.opacity = layout.showRmb ? '1' : '0.25';
    document.getElementById('mRmb').setAttribute('fill', rmbOn ? accent : idleZone);
    document.getElementById('mRmbTxt').style.opacity = layout.showRmb ? '1' : '0.25';
    document.getElementById('mRmbTxt').setAttribute('fill', rmbOn ? '#fff' : idleFg);
    document.getElementById('mWheel').style.opacity = layout.showScr ? '1' : '0.25';
    document.getElementById('mWheel').setAttribute('fill', whlOn ? accent : idleWheel);
    document.getElementById('mWheel').setAttribute('stroke', whlOn ? 'rgba(255,255,255,.86)' : idleBorder);
    document.getElementById('mUp').style.opacity = layout.showScr ? '1' : '0';
    document.getElementById('mDown').style.opacity = layout.showScr ? '1' : '0';
    document.getElementById('mUp').setAttribute('fill', s.wheelDirection > 0 ? accent : idleChev);
    document.getElementById('mDown').setAttribute('fill', s.wheelDirection < 0 ? accent : idleChev);
    document.getElementById('mFwd').style.display = layout.showMb5 ? 'block' : 'none';
    document.getElementById('mFwd').setAttribute('fill', fwdOn ? accent : idleZone);
    document.getElementById('mFwd').setAttribute('stroke', fwdOn ? 'rgba(255,255,255,.86)' : idleBorder);
    document.getElementById('mBack').style.display = layout.showMb4 ? 'block' : 'none';
    document.getElementById('mBack').setAttribute('fill', backOn ? accent : idleZone);
    document.getElementById('mBack').setAttribute('stroke', backOn ? 'rgba(255,255,255,.86)' : idleBorder);
  }
};
</script></body></html>";

        private static string BuildGamepadHtml() => @"<!DOCTYPE html>
<html><head><meta charset=""utf-8""><meta name=""color-scheme"" content=""light""><title>Keyviz Gamepad</title>
<style>
  html,body{margin:0;padding:0;width:100%;height:100%;background:transparent !important;overflow:hidden;display:flex;align-items:center;justify-content:center;font-family:'Segoe UI Variable Text','Segoe UI',system-ui,sans-serif;}
  svg{width:100%;height:100%;max-width:340px;}
</style></head>
<body>
<svg viewBox=""0 0 340 224"" xmlns=""http://www.w3.org/2000/svg"">
  <defs>
    <clipPath id=""ltClip""><rect x=""58"" y=""4"" width=""54"" height=""21"" rx=""8""/></clipPath>
    <clipPath id=""rtClip""><rect x=""228"" y=""4"" width=""54"" height=""21"" rx=""8""/></clipPath>
    <linearGradient id=""bodyGrad"" x1=""0"" y1=""0"" x2=""0"" y2=""1"">
      <stop offset=""0%"" stop-color=""rgba(27,33,48,.92)""/>
      <stop offset=""100%"" stop-color=""rgba(16,20,31,.94)""/>
    </linearGradient>
    <radialGradient id=""wellGrad"">
      <stop offset=""0%"" stop-color=""rgba(7,9,15,.87)""/>
      <stop offset=""100%"" stop-color=""rgba(18,23,34,.93)""/>
    </radialGradient>
  </defs>
  <rect x=""58"" y=""4"" width=""54"" height=""21"" rx=""8"" fill=""rgba(24,30,44,.8)"" stroke=""rgba(255,255,255,.47)"" stroke-width=""1.3""/>
  <rect id=""ltBar"" x=""58"" y=""25"" width=""54"" height=""0"" fill=""#3A86FF"" clip-path=""url(#ltClip)""/>
  <text x=""85"" y=""18"" text-anchor=""middle"" fill=""#f1f5f9"" font-size=""9.5"" font-weight=""700"">LT</text>
  <rect x=""228"" y=""4"" width=""54"" height=""21"" rx=""8"" fill=""rgba(24,30,44,.8)"" stroke=""rgba(255,255,255,.47)"" stroke-width=""1.3""/>
  <rect id=""rtBar"" x=""228"" y=""25"" width=""54"" height=""0"" fill=""#3A86FF"" clip-path=""url(#rtClip)""/>
  <text x=""255"" y=""18"" text-anchor=""middle"" fill=""#f1f5f9"" font-size=""9.5"" font-weight=""700"">RT</text>
  <path id=""lb"" d=""M 48,47 C 58,32 82,27 116,28 L 118,41 C 86,40 66,44 54,53 Z"" fill=""rgba(35,42,58,.83)"" stroke=""rgba(255,255,255,.47)"" stroke-width=""1.25"" stroke-linejoin=""round""/>
  <text x=""85"" y=""40"" text-anchor=""middle"" fill=""#f1f5f9"" font-size=""8.5"" font-weight=""700"">LB</text>
  <path id=""rb"" d=""M 292,47 C 282,32 258,27 224,28 L 222,41 C 254,40 274,44 286,53 Z"" fill=""rgba(35,42,58,.83)"" stroke=""rgba(255,255,255,.47)"" stroke-width=""1.25"" stroke-linejoin=""round""/>
  <text x=""255"" y=""40"" text-anchor=""middle"" fill=""#f1f5f9"" font-size=""8.5"" font-weight=""700"">RB</text>
  <path d=""M 88,48 C 122,42 218,42 252,48 C 286,54 312,84 322,130 C 330,168 320,204 294,212 C 272,218 252,204 236,174 C 228,158 214,154 196,154 L 144,154 C 126,154 112,158 104,174 C 88,204 68,218 46,212 C 20,204 10,168 18,130 C 28,84 54,54 88,48 Z"" fill=""url(#bodyGrad)"" stroke=""rgba(255,255,255,.53)"" stroke-width=""1.75"" stroke-linejoin=""round""/>
  <path d=""M 90,52 C 123,46 217,46 250,52 C 282,58 307,86 317,130 C 324,165 315,199 292,206 C 273,212 256,199 241,171 C 232,153 216,149 196,149 L 144,149 C 124,149 108,153 99,171 C 84,199 67,212 48,206 C 25,199 16,165 23,130 C 33,86 58,58 90,52 Z"" fill=""none"" stroke=""rgba(255,255,255,.15)"" stroke-width=""1""/>
  <rect x=""134"" y=""49"" width=""72"" height=""16"" rx=""8"" fill=""rgba(10,13,20,.6)"" stroke=""rgba(255,255,255,.22)"" stroke-width=""0.9""/>
  <text id=""slotTxt"" x=""170"" y=""60"" text-anchor=""middle"" fill=""#e2e8f0"" font-size=""8.5"" font-weight=""600"">P1 · Xbox</text>
  <rect id=""backBtn"" x=""124"" y=""80"" width=""22"" height=""12"" rx=""6"" fill=""rgba(38,45,62,.8)"" stroke=""rgba(255,255,255,.4)""/>
  <circle cx=""170"" cy=""86"" r=""14"" fill=""rgba(255,255,255,.18)"" stroke=""rgba(255,255,255,.25)"" stroke-width=""0.8""/>
  <circle id=""guideBtn"" cx=""170"" cy=""86"" r=""12"" fill=""rgba(38,45,62,.8)"" stroke=""rgba(255,255,255,.67)"" stroke-width=""1.2""/>
  <text x=""170"" y=""90"" text-anchor=""middle"" fill=""rgba(255,255,255,.9)"" font-size=""10"" font-weight=""700"">✕</text>
  <rect id=""startBtn"" x=""194"" y=""80"" width=""22"" height=""12"" rx=""6"" fill=""rgba(38,45,62,.8)"" stroke=""rgba(255,255,255,.4)""/>
  <circle cx=""82"" cy=""92"" r=""24"" fill=""url(#wellGrad)"" stroke=""rgba(255,255,255,.33)"" stroke-width=""1.25""/>
  <circle id=""ls"" cx=""82"" cy=""92"" r=""13"" fill=""#2e374b"" stroke=""rgba(255,255,255,.8)"" stroke-width=""1.4""/>
  <circle cx=""116"" cy=""126"" r=""19"" fill=""rgba(10,13,21,.67)"" stroke=""rgba(255,255,255,.22)""/>
  <rect id=""du"" x=""110"" y=""108"" width=""12"" height=""15"" rx=""2.5"" fill=""rgba(38,45,62,.87)"" stroke=""rgba(255,255,255,.4)"" stroke-width=""0.9""/>
  <rect id=""dd"" x=""110"" y=""129"" width=""12"" height=""15"" rx=""2.5"" fill=""rgba(38,45,62,.87)"" stroke=""rgba(255,255,255,.4)"" stroke-width=""0.9""/>
  <rect id=""dl"" x=""98"" y=""120"" width=""15"" height=""12"" rx=""2.5"" fill=""rgba(38,45,62,.87)"" stroke=""rgba(255,255,255,.4)"" stroke-width=""0.9""/>
  <rect id=""dr"" x=""119"" y=""120"" width=""15"" height=""12"" rx=""2.5"" fill=""rgba(38,45,62,.87)"" stroke=""rgba(255,255,255,.4)"" stroke-width=""0.9""/>
  <rect x=""110.5"" y=""120.5"" width=""11"" height=""11"" fill=""#262d3e""/>
  <circle cx=""216"" cy=""124"" r=""23"" fill=""url(#wellGrad)"" stroke=""rgba(255,255,255,.33)"" stroke-width=""1.25""/>
  <circle id=""rs"" cx=""216"" cy=""124"" r=""13"" fill=""#2e374b"" stroke=""rgba(255,255,255,.8)"" stroke-width=""1.4""/>
  <circle id=""btnY"" cx=""258"" cy=""72"" r=""11"" fill=""rgba(35,42,58,.87)"" stroke=""#eab308"" stroke-width=""1.6""/><text id=""txtY"" x=""258"" y=""76"" text-anchor=""middle"" fill=""#fff"" font-size=""10.5"" font-weight=""700"">Y</text>
  <circle id=""btnX"" cx=""238"" cy=""92"" r=""11"" fill=""rgba(35,42,58,.87)"" stroke=""#3b82f6"" stroke-width=""1.6""/><text id=""txtX"" x=""238"" y=""96"" text-anchor=""middle"" fill=""#fff"" font-size=""10.5"" font-weight=""700"">X</text>
  <circle id=""btnB"" cx=""278"" cy=""92"" r=""11"" fill=""rgba(35,42,58,.87)"" stroke=""#ef4444"" stroke-width=""1.6""/><text id=""txtB"" x=""278"" y=""96"" text-anchor=""middle"" fill=""#fff"" font-size=""10.5"" font-weight=""700"">B</text>
  <circle id=""btnA"" cx=""258"" cy=""112"" r=""11"" fill=""rgba(35,42,58,.87)"" stroke=""#22c55e"" stroke-width=""1.6""/><text id=""txtA"" x=""258"" y=""116"" text-anchor=""middle"" fill=""#fff"" font-size=""10.5"" font-weight=""700"">A</text>
</svg>
<script>
const es = new EventSource('/events');
es.onmessage = e => {
  const s = JSON.parse(e.data);
  const accent = s.gamepadAccent || '#3A86FF';
  const btns = new Set(s.gamepadButtons||[]);
  const lay = s.gamepadLayout || 'xbox';
  const txtMap = lay==='playstation' ? {Y:'△',X:'□',B:'○',A:'×'} : lay==='switch' ? {Y:'X',X:'Y',B:'A',A:'B'} : {Y:'Y',X:'X',B:'B',A:'A'};
  document.getElementById('txtY').textContent = txtMap.Y;
  document.getElementById('txtX').textContent = txtMap.X;
  document.getElementById('txtB').textContent = txtMap.B;
  document.getElementById('txtA').textContent = txtMap.A;
  document.getElementById('slotTxt').textContent = `P${(s.gamepadSlot??0)+1} · ${lay==='playstation'?'PS':lay==='switch'?'Switch':'Xbox'}`;
  const ltH = Math.round((s.lt||0)*21);
  document.getElementById('ltBar').setAttribute('y', 25-ltH);
  document.getElementById('ltBar').setAttribute('height', ltH);
  document.getElementById('ltBar').setAttribute('fill', accent);
  const rtH = Math.round((s.rt||0)*21);
  document.getElementById('rtBar').setAttribute('y', 25-rtH);
  document.getElementById('rtBar').setAttribute('height', rtH);
  document.getElementById('rtBar').setAttribute('fill', accent);
  document.getElementById('lb').setAttribute('fill', btns.has('LB')?accent:'rgba(35,42,58,.83)');
  document.getElementById('rb').setAttribute('fill', btns.has('RB')?accent:'rgba(35,42,58,.83)');
  document.getElementById('ls').setAttribute('cx', 82 + (s.lx||0)*12);
  document.getElementById('ls').setAttribute('cy', 92 - (s.ly||0)*12);
  document.getElementById('rs').setAttribute('cx', 216 + (s.rx||0)*11);
  document.getElementById('rs').setAttribute('cy', 124 - (s.ry||0)*11);
  document.getElementById('ls').setAttribute('fill', btns.has('LS')?accent:'#2e374b');
  document.getElementById('rs').setAttribute('fill', btns.has('RS')?accent:'#2e374b');
  document.getElementById('backBtn').setAttribute('fill', btns.has('Back')?accent:'rgba(38,45,62,.8)');
  document.getElementById('startBtn').setAttribute('fill', btns.has('Start')?accent:'rgba(38,45,62,.8)');
  document.getElementById('guideBtn').setAttribute('fill', btns.has('Guide')?accent:'rgba(38,45,62,.8)');
  document.getElementById('du').setAttribute('fill', btns.has('DPadUp')?accent:'rgba(38,45,62,.87)');
  document.getElementById('dd').setAttribute('fill', btns.has('DPadDown')?accent:'rgba(38,45,62,.87)');
  document.getElementById('dl').setAttribute('fill', btns.has('DPadLeft')?accent:'rgba(38,45,62,.87)');
  document.getElementById('dr').setAttribute('fill', btns.has('DPadRight')?accent:'rgba(38,45,62,.87)');
  document.getElementById('btnA').setAttribute('fill', btns.has('South')?(s.gamepadFaceColors?'#22c55e':accent):'rgba(35,42,58,.87)');
  document.getElementById('btnB').setAttribute('fill', btns.has('East')?(s.gamepadFaceColors?'#ef4444':accent):'rgba(35,42,58,.87)');
  document.getElementById('btnX').setAttribute('fill', btns.has('West')?(s.gamepadFaceColors?'#3b82f6':accent):'rgba(35,42,58,.87)');
  document.getElementById('btnY').setAttribute('fill', btns.has('North')?(s.gamepadFaceColors?'#eab308':accent):'rgba(35,42,58,.87)');
};
</script></body></html>";

        private static string BuildKeycapsHtml() => @"<!DOCTYPE html>
<html><head><meta charset=""utf-8""><title>Keyviz Keycap Stream</title>
<style>
  html,body{margin:0;padding:10px;background:transparent;overflow:hidden;font-family:'Segoe UI Variable Text','Segoe UI',system-ui,sans-serif;}
  #root{display:flex;flex-direction:column;gap:8px;align-items:center;}
  .grp{display:inline-flex;gap:8px;padding:8px 12px;border-radius:12px;background:rgba(20,24,34,.82);align-items:center;}
  .cap{position:relative;min-width:44px;height:44px;padding:0 12px;border-radius:10px;background:linear-gradient(#fff,#e2e2e2);color:#111;border:2px solid #1a1a1a;display:flex;align-items:center;justify-content:center;gap:6px;font-size:20px;font-weight:700;box-shadow:0 3px 0 #1a1a1a;}
  .cap.mod{background:linear-gradient(#3a86ff,#2563eb);color:#fff;border-color:#1d4ed8;box-shadow:0 3px 0 #1d4ed8;}
  .cap .ico{width:0.86em;height:0.86em;display:inline-flex;align-items:center;justify-content:center;flex-shrink:0;}
  .cap .ico svg{width:100%;height:100%;display:block;}
  .cnt{position:absolute;top:-7px;right:-7px;background:#ef4444;color:#fff;font-size:11px;font-weight:700;border-radius:99px;padding:1px 6px;}
</style></head>
<body><div id=""root""></div>
<script>
const es = new EventSource('/events');
es.onmessage = e => {
  const s = JSON.parse(e.data);
  const root = document.getElementById('root');
  root.innerHTML = '';
  (s.keycapGroups||[]).forEach(g=>{
    const gd = document.createElement('div'); gd.className='grp';
    (g.items||[]).forEach(it=>{
      const c = document.createElement('div'); c.className='cap'+(it.isModifier?' mod':'');
      if (it.label) { const t=document.createElement('span'); t.textContent=it.label; c.appendChild(t); }
      if (it.iconSvg) { const ic=document.createElement('span'); ic.className='ico'; ic.innerHTML=it.iconSvg; c.appendChild(ic); }
      else if (it.glyph) { const t=document.createElement('span'); t.textContent=it.glyph; c.appendChild(t); }
      if (it.pressedCount > 1) { const b=document.createElement('span'); b.className='cnt'; b.textContent='×'+it.pressedCount; c.appendChild(b); }
      gd.appendChild(c);
    });
    root.appendChild(gd);
  });
};
</script></body></html>";

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            Stop();
            _dirtyEvent.Dispose();
        }
    }
}
