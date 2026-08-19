using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Net.WebSockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

namespace AirTouchProStandalone
{
    class Program
    {
        #region Win32 API
        [DllImport("kernel32.dll")]
        static extern IntPtr GetConsoleWindow();

        [DllImport("user32.dll")]
        static extern bool ShowWindow(IntPtr hWnd, int nCmdShow);

        const int SW_HIDE = 0;
        const int SW_SHOW = 5;

        [DllImport("user32.dll")]
        static extern IntPtr GetDC(IntPtr hWnd);

        [DllImport("user32.dll")]
        static extern int ReleaseDC(IntPtr hWnd, IntPtr hDC);

        [DllImport("gdi32.dll")]
        static extern IntPtr CreateCompatibleDC(IntPtr hDC);

        [DllImport("gdi32.dll")]
        static extern IntPtr CreateCompatibleBitmap(IntPtr hDC, int nWidth, int nHeight);

        [DllImport("gdi32.dll")]
        static extern IntPtr SelectObject(IntPtr hDC, IntPtr hObject);

        [DllImport("gdi32.dll")]
        static extern bool BitBlt(IntPtr hdcDest, int nXDest, int nYDest, int nWidth, int nHeight, IntPtr hdcSrc, int nXSrc, int nYSrc, uint dwRop);

        [DllImport("gdi32.dll")]
        static extern bool DeleteDC(IntPtr hDC);

        [DllImport("gdi32.dll")]
        static extern bool DeleteObject(IntPtr hObject);

        [DllImport("user32.dll")]
        static extern int GetSystemMetrics(int nIndex);

        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        [DllImport("user32.dll")]
        static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        static extern bool SetCursorPos(int X, int Y);

        [DllImport("user32.dll")]
        static extern bool GetCursorInfo(out CURSORINFO pci);

        [DllImport("user32.dll")]
        static extern bool DrawIcon(IntPtr hDC, int X, int Y, IntPtr hIcon);

        [DllImport("user32.dll")]
        static extern void mouse_event(uint dwFlags, int dx, int dy, uint dwData, UIntPtr dwExtraInfo);

        [DllImport("user32.dll")]
        static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        [DllImport("user32.dll", SetLastError = true)]
        static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        const uint SRCCOPY = 0x00CC0020;
        const int SM_CXSCREEN = 0;
        const int SM_CYSCREEN = 1;
        const int CURSOR_SHOWING = 0x00000001;

        const uint MOUSEEVENTF_MOVE = 0x0001;
        const uint MOUSEEVENTF_LEFTDOWN = 0x0002;
        const uint MOUSEEVENTF_LEFTUP = 0x0004;
        const uint MOUSEEVENTF_RIGHTDOWN = 0x0008;
        const uint MOUSEEVENTF_RIGHTUP = 0x0010;
        const uint MOUSEEVENTF_MIDDLEDOWN = 0x0020;
        const uint MOUSEEVENTF_MIDDLEUP = 0x0040;
        const uint MOUSEEVENTF_WHEEL = 0x0800;

        const uint KEYEVENTF_KEYUP = 0x0002;
        const uint KEYEVENTF_UNICODE = 0x0004;

        [StructLayout(LayoutKind.Sequential)]
        struct POINT
        {
            public int X;
            public int Y;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct CURSORINFO
        {
            public int cbSize;
            public int flags;
            public IntPtr hCursor;
            public POINT ptScreenPos;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct INPUT
        {
            public uint type;
            public InputUnion u;
        }

        [StructLayout(LayoutKind.Explicit)]
        struct InputUnion
        {
            [FieldOffset(0)] public MOUSEINPUT mi;
            [FieldOffset(0)] public KEYBDINPUT ki;
            [FieldOffset(0)] public HARDWAREINPUT hi;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct MOUSEINPUT
        {
            public int dx;
            public int dy;
            public uint mouseData;
            public uint dwFlags;
            public uint time;
            public UIntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct KEYBDINPUT
        {
            public ushort wVk;
            public ushort wScan;
            public uint dwFlags;
            public uint time;
            public UIntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        struct HARDWAREINPUT
        {
            public uint uMsg;
            public ushort wParamL;
            public ushort wParamH;
        }
        #endregion

        // Embedded Frontend Assets
        static readonly byte[] IndexHtmlBytes = Convert.FromBase64String("{{HTML_B64}}");
        static readonly byte[] StyleCssBytes = Convert.FromBase64String("{{CSS_B64}}");
        static readonly byte[] AppJsBytes = Convert.FromBase64String("{{JS_B64}}");

        // Configuration & State
        static int HTTP_PORT = 3000;
        static string SESSION_PIN = "1234";
        static string activeTunnelUrl = "http://localhost:3000";
        static string customTunnelToken = "";
        static int screenW = 1920;
        static int screenH = 1080;
        static bool isSilentMode = false;

        static volatile int jpegQuality = 75;
        static volatile int scalePercent = 100;
        static volatile int targetFps = 30;
        static volatile bool isRunning = true;

        static ImageCodecInfo jpegEncoder = null;
        static EncoderParameters encoderParams = null;
        static readonly object encoderLock = new object();

        // Connected WebSockets
        class ClientConnection
        {
            public WebSocket Socket;
            public bool IsAuthenticated;
            public bool IsSendingFrame;
        }
        static readonly List<ClientConnection> clients = new List<ClientConnection>();
        static readonly object clientsLock = new object();

        #region Config Management (Permanent PIN & Settings)
        static string GetConfigFilePath()
        {
            string localPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "config.json");
            if (File.Exists(localPath)) return localPath;

            string appDataDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KittuAirTouchPro");
            if (!Directory.Exists(appDataDir))
            {
                try { Directory.CreateDirectory(appDataDir); } catch { }
            }
            return Path.Combine(appDataDir, "config.json");
        }

        static void LoadOrCreateConfig()
        {
            string cfgPath = GetConfigFilePath();
            try
            {
                if (File.Exists(cfgPath))
                {
                    string json = File.ReadAllText(cfgPath);
                    string pin = GetJsonString(json, "pin");
                    if (!string.IsNullOrEmpty(pin)) SESSION_PIN = pin;

                    string token = GetJsonString(json, "tunnelToken");
                    if (!string.IsNullOrEmpty(token)) customTunnelToken = token;

                    var portVal = GetJsonDouble(json, "port");
                    if (portVal.HasValue) HTTP_PORT = (int)portVal.Value;
                }
                else
                {
                    // Generate permanent default PIN
                    SESSION_PIN = new Random().Next(1000, 9999).ToString();
                    string initialJson = "{\r\n  \"pin\": \"" + SESSION_PIN + "\",\r\n  \"deviceName\": \"Kittu-Laptop\",\r\n  \"port\": 3000,\r\n  \"tunnelToken\": \"\"\r\n}";
                    File.WriteAllText(cfgPath, initialJson, Encoding.UTF8);
                }
            }
            catch
            {
                SESSION_PIN = "1234";
            }
        }
        #endregion

        static ImageCodecInfo GetEncoder(ImageFormat format)
        {
            ImageCodecInfo[] codecs = ImageCodecInfo.GetImageDecoders();
            foreach (ImageCodecInfo codec in codecs)
            {
                if (codec.FormatID == format.Guid)
                    return codec;
            }
            return null;
        }

        static void UpdateJpegEncoder(int quality)
        {
            lock (encoderLock)
            {
                jpegQuality = Math.Max(10, Math.Min(100, quality));
                jpegEncoder = GetEncoder(ImageFormat.Jpeg);
                EncoderParameters p = new EncoderParameters(1);
                p.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, (long)jpegQuality);
                encoderParams = p;
            }
        }

        #region Input Execution
        static void MoveAbsolute(int x, int y) { SetCursorPos(x, y); }
        static void MoveRelative(int dx, int dy)
        {
            POINT pt;
            if (GetCursorPos(out pt)) SetCursorPos(pt.X + dx, pt.Y + dy);
            mouse_event(MOUSEEVENTF_MOVE, dx, dy, 0, UIntPtr.Zero);
        }
        static void MouseDown(string btn)
        {
            string b = (btn ?? "left").ToLower();
            if (b == "left") mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
            else if (b == "right") mouse_event(MOUSEEVENTF_RIGHTDOWN, 0, 0, 0, UIntPtr.Zero);
            else if (b == "middle") mouse_event(MOUSEEVENTF_MIDDLEDOWN, 0, 0, 0, UIntPtr.Zero);
        }
        static void MouseUp(string btn)
        {
            string b = (btn ?? "left").ToLower();
            if (b == "left") mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
            else if (b == "right") mouse_event(MOUSEEVENTF_RIGHTUP, 0, 0, 0, UIntPtr.Zero);
            else if (b == "middle") mouse_event(MOUSEEVENTF_MIDDLEUP, 0, 0, 0, UIntPtr.Zero);
        }
        static void MouseClick(string btn)
        {
            string b = (btn ?? "left").ToLower();
            if (b == "left")
            {
                mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
                Thread.Sleep(10);
                mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
            }
            else if (b == "right")
            {
                mouse_event(MOUSEEVENTF_RIGHTDOWN, 0, 0, 0, UIntPtr.Zero);
                Thread.Sleep(10);
                mouse_event(MOUSEEVENTF_RIGHTUP, 0, 0, 0, UIntPtr.Zero);
            }
            else if (b == "middle")
            {
                mouse_event(MOUSEEVENTF_MIDDLEDOWN, 0, 0, 0, UIntPtr.Zero);
                Thread.Sleep(10);
                mouse_event(MOUSEEVENTF_MIDDLEUP, 0, 0, 0, UIntPtr.Zero);
            }
            else if (b == "double")
            {
                mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
                mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
                Thread.Sleep(30);
                mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
                mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
            }
        }
        static void ClickAbsolute(int x, int y, string btn)
        {
            SetCursorPos(x, y);
            Thread.Sleep(5);
            MouseClick(btn);
        }
        static void MouseScroll(int delta) { mouse_event(MOUSEEVENTF_WHEEL, 0, 0, (uint)delta, UIntPtr.Zero); }

        static byte GetVirtualKey(string key)
        {
            if (string.IsNullOrEmpty(key)) return 0;
            switch (key.ToUpper())
            {
                case "ENTER":
                case "RETURN": return 0x0D;
                case "BACKSPACE":
                case "BACK": return 0x08;
                case "TAB": return 0x09;
                case "ESCAPE":
                case "ESC": return 0x1B;
                case "SPACE": return 0x20;
                case "DELETE":
                case "DEL": return 0x2E;
                case "INSERT":
                case "INS": return 0x2D;
                case "HOME": return 0x24;
                case "END": return 0x23;
                case "PAGEUP":
                case "PGUP": return 0x21;
                case "PAGEDOWN":
                case "PGDN": return 0x22;
                case "UP": return 0x26;
                case "DOWN": return 0x28;
                case "LEFT": return 0x25;
                case "RIGHT": return 0x27;
                case "LWIN":
                case "WIN":
                case "WINDOWS": return 0x5B;
                case "CTRL":
                case "CONTROL": return 0x11;
                case "ALT": return 0x12;
                case "SHIFT": return 0x10;
                case "CAPSLOCK": return 0x14;
                case "F1": return 0x70;
                case "F2": return 0x71;
                case "F3": return 0x72;
                case "F4": return 0x73;
                case "F5": return 0x74;
                case "F6": return 0x75;
                case "F7": return 0x76;
                case "F8": return 0x77;
                case "F9": return 0x78;
                case "F10": return 0x79;
                case "F11": return 0x7A;
                case "F12": return 0x7B;
                case "VOLUP":
                case "VOLUME_UP": return 0xAF;
                case "VOLDOWN":
                case "VOLUME_DOWN": return 0xAE;
                case "MUTE":
                case "VOLUME_MUTE": return 0xAD;
                case "PLAY":
                case "PLAY_PAUSE": return 0xB3;
                case "NEXT":
                case "MEDIA_NEXT": return 0xB0;
                case "PREV":
                case "MEDIA_PREV": return 0xB1;
                default:
                    if (key.Length == 1)
                    {
                        char c = char.ToUpper(key[0]);
                        if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9')) return (byte)c;
                    }
                    return 0;
            }
        }

        static void SendKey(byte vk)
        {
            if (vk == 0) return;
            keybd_event(vk, 0, 0, UIntPtr.Zero);
            Thread.Sleep(10);
            keybd_event(vk, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }

        static void SendKeyCombo(string mod1, string mod2, string key)
        {
            byte vMod1 = GetVirtualKey(mod1);
            byte vMod2 = !string.IsNullOrEmpty(mod2) ? GetVirtualKey(mod2) : (byte)0;
            byte vKey = GetVirtualKey(key);

            if (vMod1 != 0) keybd_event(vMod1, 0, 0, UIntPtr.Zero);
            if (vMod2 != 0) keybd_event(vMod2, 0, 0, UIntPtr.Zero);
            if (vKey != 0)
            {
                keybd_event(vKey, 0, 0, UIntPtr.Zero);
                Thread.Sleep(15);
                keybd_event(vKey, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            }
            if (vMod2 != 0) keybd_event(vMod2, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            if (vMod1 != 0) keybd_event(vMod1, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }

        static void TypeUnicodeChar(char c)
        {
            INPUT[] inputs = new INPUT[2];
            inputs[0].type = 1;
            inputs[0].u.ki.wVk = 0;
            inputs[0].u.ki.wScan = (ushort)c;
            inputs[0].u.ki.dwFlags = KEYEVENTF_UNICODE;

            inputs[1].type = 1;
            inputs[1].u.ki.wVk = 0;
            inputs[1].u.ki.wScan = (ushort)c;
            inputs[1].u.ki.dwFlags = KEYEVENTF_UNICODE | KEYEVENTF_KEYUP;

            SendInput(2, inputs, Marshal.SizeOf(typeof(INPUT)));
        }

        static void SendText(string text)
        {
            if (string.IsNullOrEmpty(text)) return;
            foreach (char c in text)
            {
                TypeUnicodeChar(c);
                Thread.Sleep(4);
            }
        }
        #endregion

        #region JSON Parser & Command Dispatcher
        static string GetJsonString(string json, string key)
        {
            Match m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*\"(.*?)\"");
            return m.Success ? m.Groups[1].Value : null;
        }

        static double? GetJsonDouble(string json, string key)
        {
            Match m = Regex.Match(json, "\"" + key + "\"\\s*:\\s*([0-9.-]+)");
            if (m.Success)
            {
                double d;
                if (double.TryParse(m.Groups[1].Value, System.Globalization.NumberStyles.Any, System.Globalization.CultureInfo.InvariantCulture, out d))
                    return d;
            }
            return null;
        }

        static void ProcessClientJson(ClientConnection conn, string json)
        {
            try
            {
                string type = GetJsonString(json, "type");
                if (string.IsNullOrEmpty(type)) return;

                if (type == "auth")
                {
                    string pin = GetJsonString(json, "pin");
                    if (pin == SESSION_PIN)
                    {
                        conn.IsAuthenticated = true;
                        SendWsText(conn.Socket, "{\"type\":\"auth_success\",\"screen\":{\"width\":" + screenW + ",\"height\":" + screenH + "}}");
                        Console.WriteLine(" [🔑] Mobile authenticated with PIN.");
                    }
                    else
                    {
                        SendWsText(conn.Socket, "{\"type\":\"auth_failed\"}");
                    }
                    return;
                }

                if (!conn.IsAuthenticated) return;

                switch (type)
                {
                    case "abs_click":
                        {
                            var x = GetJsonDouble(json, "x");
                            var y = GetJsonDouble(json, "y");
                            string btn = GetJsonString(json, "button");
                            if (string.IsNullOrEmpty(btn)) btn = "left";
                            if (x.HasValue && y.HasValue)
                            {
                                int px = (int)Math.Round(x.Value * screenW);
                                int py = (int)Math.Round(y.Value * screenH);
                                ClickAbsolute(px, py, btn);
                            }
                        }
                        break;

                    case "abs_move":
                        {
                            var x = GetJsonDouble(json, "x");
                            var y = GetJsonDouble(json, "y");
                            if (x.HasValue && y.HasValue)
                            {
                                int px = (int)Math.Round(x.Value * screenW);
                                int py = (int)Math.Round(y.Value * screenH);
                                MoveAbsolute(px, py);
                            }
                        }
                        break;

                    case "abs_down":
                        {
                            var x = GetJsonDouble(json, "x");
                            var y = GetJsonDouble(json, "y");
                            string btn = GetJsonString(json, "button");
                            if (string.IsNullOrEmpty(btn)) btn = "left";
                            if (x.HasValue && y.HasValue)
                            {
                                int px = (int)Math.Round(x.Value * screenW);
                                int py = (int)Math.Round(y.Value * screenH);
                                MoveAbsolute(px, py);
                                MouseDown(btn);
                            }
                        }
                        break;

                    case "abs_up":
                        {
                            var x = GetJsonDouble(json, "x");
                            var y = GetJsonDouble(json, "y");
                            string btn = GetJsonString(json, "button");
                            if (string.IsNullOrEmpty(btn)) btn = "left";
                            if (x.HasValue && y.HasValue)
                            {
                                int px = (int)Math.Round(x.Value * screenW);
                                int py = (int)Math.Round(y.Value * screenH);
                                MoveAbsolute(px, py);
                                MouseUp(btn);
                            }
                        }
                        break;

                    case "move":
                        {
                            var dx = GetJsonDouble(json, "dx");
                            var dy = GetJsonDouble(json, "dy");
                            if (dx.HasValue && dy.HasValue)
                                MoveRelative((int)Math.Round(dx.Value), (int)Math.Round(dy.Value));
                        }
                        break;

                    case "click":
                        MouseClick(GetJsonString(json, "button"));
                        break;

                    case "mousedown":
                        MouseDown(GetJsonString(json, "button"));
                        break;

                    case "mouseup":
                        MouseUp(GetJsonString(json, "button"));
                        break;

                    case "scroll":
                        {
                            var d = GetJsonDouble(json, "delta");
                            if (d.HasValue) MouseScroll((int)Math.Round(d.Value));
                        }
                        break;

                    case "key":
                        {
                            string k = GetJsonString(json, "key");
                            if (!string.IsNullOrEmpty(k)) SendKey(GetVirtualKey(k));
                        }
                        break;

                    case "combo":
                        {
                            string mod1 = GetJsonString(json, "mod");
                            string mod2 = GetJsonString(json, "mod2");
                            string k = GetJsonString(json, "key");
                            if (!string.IsNullOrEmpty(mod1) && !string.IsNullOrEmpty(k))
                                SendKeyCombo(mod1, mod2, k);
                        }
                        break;

                    case "text":
                        {
                            string t = GetJsonString(json, "text");
                            if (!string.IsNullOrEmpty(t)) SendText(t);
                        }
                        break;

                    case "config":
                        {
                            var q = GetJsonDouble(json, "quality");
                            var sc = GetJsonDouble(json, "scale");
                            var fps = GetJsonDouble(json, "fps");
                            if (q.HasValue) UpdateJpegEncoder((int)q.Value);
                            if (sc.HasValue) scalePercent = Math.Max(30, Math.Min(100, (int)sc.Value));
                            if (fps.HasValue) targetFps = Math.Max(5, Math.Min(60, (int)fps.Value));
                        }
                        break;
                }
            }
            catch { }
        }

        static void SendWsText(WebSocket ws, string text)
        {
            if (ws.State == WebSocketState.Open)
            {
                byte[] bytes = Encoding.UTF8.GetBytes(text);
                ws.SendAsync(new ArraySegment<byte>(bytes), WebSocketMessageType.Text, true, CancellationToken.None);
            }
        }
        #endregion

        #region Screen Capture Loop
        static void StartScreenCaptureLoop()
        {
            Thread thread = new Thread(() =>
            {
                using (MemoryStream ms = new MemoryStream(120000))
                {
                    CURSORINFO pci = new CURSORINFO();
                    pci.cbSize = Marshal.SizeOf(typeof(CURSORINFO));

                    while (isRunning)
                    {
                        int activeCount = 0;
                        lock (clientsLock)
                        {
                            for (int i = clients.Count - 1; i >= 0; i--)
                            {
                                if (clients[i].Socket.State != WebSocketState.Open)
                                    clients.RemoveAt(i);
                                else if (clients[i].IsAuthenticated)
                                    activeCount++;
                            }
                        }

                        if (activeCount == 0)
                        {
                            Thread.Sleep(100);
                            continue;
                        }

                        screenW = GetSystemMetrics(SM_CXSCREEN);
                        screenH = GetSystemMetrics(SM_CYSCREEN);

                        int capW = (screenW * scalePercent) / 100;
                        int capH = (screenH * scalePercent) / 100;
                        if (capW <= 0) capW = screenW;
                        if (capH <= 0) capH = screenH;

                        IntPtr hdcSrc = GetDC(IntPtr.Zero);
                        IntPtr hdcDest = CreateCompatibleDC(hdcSrc);
                        IntPtr hBitmap = CreateCompatibleBitmap(hdcSrc, screenW, screenH);
                        IntPtr hOld = SelectObject(hdcDest, hBitmap);

                        BitBlt(hdcDest, 0, 0, screenW, screenH, hdcSrc, 0, 0, SRCCOPY);

                        try
                        {
                            if (GetCursorInfo(out pci) && pci.flags == CURSOR_SHOWING)
                                DrawIcon(hdcDest, pci.ptScreenPos.X, pci.ptScreenPos.Y, pci.hCursor);
                        }
                        catch { }

                        SelectObject(hdcDest, hOld);
                        DeleteDC(hdcDest);
                        ReleaseDC(IntPtr.Zero, hdcSrc);

                        using (Bitmap fullBmp = Image.FromHbitmap(hBitmap))
                        {
                            DeleteObject(hBitmap);

                            Bitmap sendBmp = fullBmp;
                            bool needDispose = false;

                            if (capW != screenW || capH != screenH)
                            {
                                sendBmp = new Bitmap(capW, capH);
                                using (Graphics g = Graphics.FromImage(sendBmp))
                                {
                                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                                    g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.HighQuality;
                                    g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                                    g.DrawImage(fullBmp, 0, 0, capW, capH);
                                }
                                needDispose = true;
                            }

                            ms.Position = 0;
                            ms.SetLength(0);

                            lock (encoderLock)
                            {
                                sendBmp.Save(ms, jpegEncoder, encoderParams);
                            }

                            if (needDispose) sendBmp.Dispose();

                            byte[] frameData = ms.ToArray();
                            ArraySegment<byte> buffer = new ArraySegment<byte>(frameData);

                            // Broadcast frame to authenticated clients (Zero-Buffer Bloat)
                            lock (clientsLock)
                            {
                                foreach (var c in clients)
                                {
                                    if (c.IsAuthenticated && c.Socket.State == WebSocketState.Open && !c.IsSendingFrame)
                                    {
                                        c.IsSendingFrame = true;
                                        c.Socket.SendAsync(buffer, WebSocketMessageType.Binary, true, CancellationToken.None)
                                            .ContinueWith(t => { c.IsSendingFrame = false; });
                                    }
                                }
                            }
                        }

                        int sleepMs = 1000 / Math.Max(1, targetFps);
                        Thread.Sleep(sleepMs);
                    }
                }
            });
            thread.IsBackground = true;
            thread.Start();
        }
        #endregion

        #region HTTP & WebSocket Server
        static void StartWebServer()
        {
            HttpListener listener = new HttpListener();
            listener.Prefixes.Add("http://*:" + HTTP_PORT + "/");
            listener.Prefixes.Add("http://localhost:" + HTTP_PORT + "/");

            try
            {
                listener.Start();
            }
            catch
            {
                listener = new HttpListener();
                listener.Prefixes.Add("http://localhost:" + HTTP_PORT + "/");
                listener.Prefixes.Add("http://127.0.0.1:" + HTTP_PORT + "/");
                listener.Start();
            }

            Task.Run(async () =>
            {
                while (isRunning)
                {
                    try
                    {
                        var context = await listener.GetContextAsync();

                        if (context.Request.IsWebSocketRequest)
                        {
                            HandleWebSocketRequest(context);
                        }
                        else
                        {
                            HandleHttpRequest(context);
                        }
                    }
                    catch { }
                }
            });
        }

        static void HandleHttpRequest(HttpListenerContext ctx)
        {
            try
            {
                string path = ctx.Request.Url.AbsolutePath.ToLower();
                byte[] data = null;
                string contentType = "text/html; charset=utf-8";

                if (path == "/" || path == "/index.html")
                {
                    data = IndexHtmlBytes;
                    contentType = "text/html; charset=utf-8";
                }
                else if (path == "/style.css")
                {
                    data = StyleCssBytes;
                    contentType = "text/css; charset=utf-8";
                }
                else if (path == "/app.js")
                {
                    data = AppJsBytes;
                    contentType = "application/javascript; charset=utf-8";
                }
                else if (path == "/api/ping" || path == "/api/info")
                {
                    string json = "{\"ok\":true,\"pin\":\"" + SESSION_PIN + "\",\"url\":\"" + activeTunnelUrl + "\"}";
                    data = Encoding.UTF8.GetBytes(json);
                    contentType = "application/json";
                }
                else
                {
                    data = IndexHtmlBytes;
                    contentType = "text/html; charset=utf-8";
                }

                ctx.Response.ContentType = contentType;
                ctx.Response.ContentLength64 = data.Length;
                ctx.Response.OutputStream.Write(data, 0, data.Length);
                ctx.Response.OutputStream.Close();
            }
            catch { }
        }

        static async void HandleWebSocketRequest(HttpListenerContext ctx)
        {
            try
            {
                var wsContext = await ctx.AcceptWebSocketAsync(null);
                var ws = wsContext.WebSocket;

                string queryPin = ctx.Request.QueryString["pin"];
                bool isAuth = queryPin == SESSION_PIN;

                var conn = new ClientConnection
                {
                    Socket = ws,
                    IsAuthenticated = isAuth,
                    IsSendingFrame = false
                };

                lock (clientsLock) clients.Add(conn);
                Console.WriteLine(" [📱] Mobile Connected! Total: " + clients.Count);

                string initMsg = "{\"type\":\"init\",\"authenticated\":" + (isAuth ? "true" : "false") +
                                 ",\"screen\":{\"width\":" + screenW + ",\"height\":" + screenH + "}" +
                                 ",\"pinRequired\":" + (isAuth ? "false" : "true") + "}";
                SendWsText(ws, initMsg);

                byte[] buf = new byte[8192];
                while (ws.State == WebSocketState.Open)
                {
                    var res = await ws.ReceiveAsync(new ArraySegment<byte>(buf), CancellationToken.None);
                    if (res.MessageType == WebSocketMessageType.Close) break;

                    if (res.MessageType == WebSocketMessageType.Text)
                    {
                        string json = Encoding.UTF8.GetString(buf, 0, res.Count);
                        ProcessClientJson(conn, json);
                    }
                }

                lock (clientsLock) clients.Remove(conn);
                Console.WriteLine(" [✖] Mobile Disconnected.");
            }
            catch { }
        }
        #endregion

        #region Cloudflare Tunnel
        static void StartCloudflareTunnel()
        {
            // Kill any old orphaned cloudflared processes
            try
            {
                foreach (var proc in Process.GetProcessesByName("cloudflared"))
                {
                    try { proc.Kill(); } catch { }
                }
            }
            catch { }

            // Search for cloudflared.exe in all possible locations
            string[] searchPaths = new string[]
            {
                Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "cloudflared.exe"),
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KittuAirTouchPro", "cloudflared.exe"),
                "C:\\Users\\Rajendra\\.gemini\\antigravity\\scratch\\mobile-remote-controller\\cloudflared.exe",
                Path.Combine(Path.GetTempPath(), "cloudflared.exe")
            };

            string exePath = null;
            foreach (var p in searchPaths)
            {
                if (File.Exists(p))
                {
                    exePath = p;
                    break;
                }
            }

            // If found in another folder, copy to AppData and Temp for persistence
            if (!string.IsNullOrEmpty(exePath))
            {
                try
                {
                    string targetAppDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KittuAirTouchPro");
                    if (!Directory.Exists(targetAppDir)) Directory.CreateDirectory(targetAppDir);
                    string targetPath = Path.Combine(targetAppDir, "cloudflared.exe");
                    if (!File.Exists(targetPath) && exePath != targetPath)
                    {
                        File.Copy(exePath, targetPath, true);
                    }
                }
                catch { }
            }

            if (string.IsNullOrEmpty(exePath) || !File.Exists(exePath))
            {
                activeTunnelUrl = "http://localhost:" + HTTP_PORT + "?pin=" + SESSION_PIN;
                PrintBanner();
                return;
            }

            try
            {
                Process p = new Process();
                p.StartInfo.FileName = exePath;

                if (!string.IsNullOrEmpty(customTunnelToken))
                {
                    p.StartInfo.Arguments = "tunnel run --token " + customTunnelToken;
                }
                else
                {
                    p.StartInfo.Arguments = "tunnel --url http://localhost:" + HTTP_PORT + " --http-host-header localhost";
                }

                p.StartInfo.UseShellExecute = false;
                p.StartInfo.RedirectStandardOutput = true;
                p.StartInfo.RedirectStandardError = true;
                p.StartInfo.CreateNoWindow = true;

                bool resolved = false;
                DataReceivedEventHandler handler = (s, e) =>
                {
                    if (e.Data != null && !resolved)
                    {
                        Match m = Regex.Match(e.Data, "https://[a-zA-Z0-9-]+\\.trycloudflare\\.com");
                        if (m.Success)
                        {
                            resolved = true;
                            activeTunnelUrl = m.Value + "?pin=" + SESSION_PIN;
                            SaveDesktopShortcutUrl(activeTunnelUrl);
                            PrintBanner();
                        }
                    }
                };

                p.OutputDataReceived += handler;
                p.ErrorDataReceived += handler;

                p.Start();
                p.BeginOutputReadLine();
                p.BeginErrorReadLine();

                Task.Delay(10000).ContinueWith(t =>
                {
                    if (!resolved)
                    {
                        activeTunnelUrl = "http://localhost:" + HTTP_PORT + "?pin=" + SESSION_PIN;
                        PrintBanner();
                    }
                });
            }
            catch
            {
                activeTunnelUrl = "http://localhost:" + HTTP_PORT + "?pin=" + SESSION_PIN;
                PrintBanner();
            }
        }

        static void SaveDesktopShortcutUrl(string url)
        {
            try
            {
                string desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                string htmlPath = Path.Combine(desktop, "Kittu-Mobile-Remote-Link.html");
                string htmlContent = "<!DOCTYPE html><html><head><meta http-equiv=\"refresh\" content=\"0;url=" + url + "\"><title>Kittu Air Touch Pro</title></head><body style=\"font-family:sans-serif;text-align:center;padding:50px;background:#090d16;color:#fff;\"><h2>Redirecting to Kittu Air Touch Pro...</h2><p><a href=\"" + url + "\" style=\"color:#38bdf8;font-size:20px;\">Click here if not redirected</a></p><p>Permanent PIN: <b>" + SESSION_PIN + "</b></p></body></html>";
                File.WriteAllText(htmlPath, htmlContent, Encoding.UTF8);
            }
            catch { }
        }
        #endregion

        static void PrintBanner()
        {
            if (isSilentMode) return;

            try { Console.Clear(); } catch { }
            try { Console.ForegroundColor = ConsoleColor.Cyan; } catch { }
            Console.WriteLine("================================================================");
            Console.WriteLine("        ⚡ KITTU AIR TOUCH PRO: REMOTE DESKTOP                  ");
            Console.WriteLine("================================================================");
            try { Console.ResetColor(); } catch { }

            Console.WriteLine(" [🔑] Permanent PIN: " + SESSION_PIN);
            Console.WriteLine(" [🖥️] Screen Resolution: " + screenW + "x" + screenH);
            Console.WriteLine(" [⚡] Zero-Lag 30 FPS Stream & Win32 Native Engine Ready.");
            Console.WriteLine("\n----------------------------------------------------------------");
            try { Console.ForegroundColor = ConsoleColor.Green; } catch { }
            Console.WriteLine(" [✨] REMOTE ACCESS LINK IS READY:");
            Console.WriteLine(" [🔗] Mobile me yeh Link kholein (Any 4G/5G/Wi-Fi):");
            Console.WriteLine("      " + activeTunnelUrl);
            try { Console.ResetColor(); } catch { }
            Console.WriteLine("----------------------------------------------------------------");
            Console.WriteLine(" [💡] Live Screen Mirroring + Touch-to-Click + Full Keyboard");
            Console.WriteLine(" [💡] Desktop par 'Kittu-Mobile-Remote-Link.html' shortcut ban gaya hai.");
            Console.WriteLine(" [💡] To exit, close this window or press Ctrl+C.");
            Console.WriteLine("================================================================\n");
        }

        static void Main(string[] args)
        {
            foreach (string arg in args)
            {
                if (arg.Equals("--silent", StringComparison.OrdinalIgnoreCase) || arg.Equals("-s", StringComparison.OrdinalIgnoreCase))
                {
                    isSilentMode = true;
                    try
                    {
                        IntPtr hWnd = GetConsoleWindow();
                        if (hWnd != IntPtr.Zero) ShowWindow(hWnd, SW_HIDE);
                    }
                    catch { }
                }
            }

            try { SetProcessDPIAware(); } catch { }
            Console.OutputEncoding = Encoding.UTF8;
            Console.Title = "Kittu Air Touch Pro - Live Remote Desktop";

            LoadOrCreateConfig();

            screenW = GetSystemMetrics(SM_CXSCREEN);
            screenH = GetSystemMetrics(SM_CYSCREEN);

            UpdateJpegEncoder(75);

            StartScreenCaptureLoop();
            StartWebServer();

            if (!isSilentMode) Console.WriteLine(" [🌐] Starting Global Cloudflare Tunnel...");
            StartCloudflareTunnel();

            Thread.Sleep(Timeout.Infinite);
        }
    }
}
