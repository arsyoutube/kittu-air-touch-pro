using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace RemoteCore
{
    class Program
    {
        #region Win32 API Imports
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

        // Screen Capture & Streaming settings (75% Quality + 100% 1:1 Scale = Ultra-Fast Sub-50ms latency & Sharp Text)
        static volatile int jpegQuality = 75;
        static volatile int scalePercent = 100; // 100% 1:1 Native Resolution for Crystal Clear text
        static volatile int targetFps = 30; // 30 FPS Smooth Real-Time Streaming
        static volatile bool isRunning = true;
        static volatile bool streamActive = false;

        static ImageCodecInfo jpegEncoder = null;
        static EncoderParameters encoderParams = null;
        static readonly object encoderLock = new object();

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

        #region Input Simulation
        static void MoveAbsolute(int x, int y)
        {
            SetCursorPos(x, y);
        }

        static void MoveRelative(int dx, int dy)
        {
            POINT current;
            if (GetCursorPos(out current))
            {
                SetCursorPos(current.X + dx, current.Y + dy);
            }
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
                Thread.Sleep(15);
                mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
            }
            else if (b == "right")
            {
                mouse_event(MOUSEEVENTF_RIGHTDOWN, 0, 0, 0, UIntPtr.Zero);
                Thread.Sleep(15);
                mouse_event(MOUSEEVENTF_RIGHTUP, 0, 0, 0, UIntPtr.Zero);
            }
            else if (b == "middle")
            {
                mouse_event(MOUSEEVENTF_MIDDLEDOWN, 0, 0, 0, UIntPtr.Zero);
                Thread.Sleep(15);
                mouse_event(MOUSEEVENTF_MIDDLEUP, 0, 0, 0, UIntPtr.Zero);
            }
            else if (b == "double")
            {
                mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
                mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
                Thread.Sleep(40);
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

        static void MouseScroll(int delta)
        {
            mouse_event(MOUSEEVENTF_WHEEL, 0, 0, (uint)delta, UIntPtr.Zero);
        }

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
                        if ((c >= 'A' && c <= 'Z') || (c >= '0' && c <= '9'))
                            return (byte)c;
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

        #region Command Processing
        static void ExecuteCommand(string line)
        {
            if (string.IsNullOrEmpty(line)) return;
            string[] parts = line.Split(new char[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length == 0) return;

            string cmd = parts[0].ToLower();
            switch (cmd)
            {
                case "abs_move": // abs_move <x> <y>
                    if (parts.Length >= 3)
                        MoveAbsolute(int.Parse(parts[1]), int.Parse(parts[2]));
                    break;

                case "abs_click": // abs_click <x> <y> <left|right|double>
                    if (parts.Length >= 4)
                        ClickAbsolute(int.Parse(parts[1]), int.Parse(parts[2]), parts[3]);
                    else if (parts.Length == 3)
                        ClickAbsolute(int.Parse(parts[1]), int.Parse(parts[2]), "left");
                    break;

                case "m": // Relative move: m <dx> <dy>
                    if (parts.Length >= 3)
                        MoveRelative(int.Parse(parts[1]), int.Parse(parts[2]));
                    break;

                case "c": // Click: c <left|right|middle|double>
                    if (parts.Length >= 2)
                        MouseClick(parts[1]);
                    break;

                case "d": // Mouse Down: d <left|right>
                    if (parts.Length >= 2)
                        MouseDown(parts[1]);
                    break;

                case "u": // Mouse Up: u <left|right>
                    if (parts.Length >= 2)
                        MouseUp(parts[1]);
                    break;

                case "s": // Scroll: s <delta>
                    if (parts.Length >= 2)
                        MouseScroll(int.Parse(parts[1]));
                    break;

                case "k": // Key: k <key>
                    if (parts.Length >= 2)
                        SendKey(GetVirtualKey(parts[1]));
                    break;

                case "combo": // combo <mod1> <mod2_or_key> [key]
                    if (parts.Length == 3)
                        SendKeyCombo(parts[1], null, parts[2]);
                    else if (parts.Length >= 4)
                        SendKeyCombo(parts[1], parts[2], parts[3]);
                    break;

                case "t": // Text: t <text>
                    if (line.Length > 2)
                        SendText(line.Substring(2));
                    break;

                case "quality": // quality <10-100>
                    if (parts.Length >= 2)
                    {
                        int q = int.Parse(parts[1]);
                        UpdateJpegEncoder(q);
                    }
                    break;

                case "scale": // scale <30-100>
                    if (parts.Length >= 2)
                    {
                        int sc = int.Parse(parts[1]);
                        scalePercent = Math.Max(30, Math.Min(100, sc));
                    }
                    break;

                case "fps": // fps <5-60>
                    if (parts.Length >= 2)
                    {
                        int f = int.Parse(parts[1]);
                        targetFps = Math.Max(5, Math.Min(60, f));
                    }
                    break;

                case "stream": // stream <on|off>
                    if (parts.Length >= 2)
                    {
                        streamActive = parts[1].ToLower() == "on" || parts[1] == "1";
                    }
                    break;
            }
        }
        #endregion

        #region TCP Streaming Server
        static void StartTcpServer(int port)
        {
            TcpListener listener = new TcpListener(IPAddress.Loopback, port);
            listener.Start();
            Console.WriteLine("TCP_READY:" + port);

            // Stdin command reader thread
            Thread cmdThread = new Thread(() =>
            {
                string line;
                while ((line = Console.ReadLine()) != null)
                {
                    try { ExecuteCommand(line); } catch { }
                }
            });
            cmdThread.IsBackground = true;
            cmdThread.Start();

            // Accept Node.js client socket
            while (isRunning)
            {
                try
                {
                    TcpClient client = listener.AcceptTcpClient();
                    client.NoDelay = true;
                    client.SendBufferSize = 131072;

                    Console.WriteLine("CLIENT_CONNECTED");
                    streamActive = true;

                    NetworkStream stream = client.GetStream();

                    // Read commands from socket in background
                    Thread clientReadThread = new Thread(() =>
                    {
                        try
                        {
                            byte[] readBuf = new byte[4096];
                            StringBuilder sb = new StringBuilder();
                            while (client.Connected)
                            {
                                int read = stream.Read(readBuf, 0, readBuf.Length);
                                if (read <= 0) break;
                                string chunk = Encoding.UTF8.GetString(readBuf, 0, read);
                                sb.Append(chunk);
                                int nlIdx;
                                while ((nlIdx = sb.ToString().IndexOf('\n')) >= 0)
                                {
                                    string cmdLine = sb.ToString().Substring(0, nlIdx).Trim();
                                    sb.Remove(0, nlIdx + 1);
                                    if (!string.IsNullOrEmpty(cmdLine))
                                    {
                                        ExecuteCommand(cmdLine);
                                    }
                                }
                            }
                        }
                        catch { }
                    });
                    clientReadThread.IsBackground = true;
                    clientReadThread.Start();

                    // Screen Streaming Loop
                    using (MemoryStream ms = new MemoryStream(150000))
                    {
                        CURSORINFO pci = new CURSORINFO();
                        pci.cbSize = Marshal.SizeOf(typeof(CURSORINFO));

                        while (client.Connected && isRunning)
                        {
                            if (!streamActive)
                            {
                                Thread.Sleep(100);
                                continue;
                            }

                            int screenW = GetSystemMetrics(SM_CXSCREEN);
                            int screenH = GetSystemMetrics(SM_CYSCREEN);

                            int capW = (screenW * scalePercent) / 100;
                            int capH = (screenH * scalePercent) / 100;

                            if (capW <= 0) capW = screenW;
                            if (capH <= 0) capH = screenH;

                            IntPtr hdcSrc = GetDC(IntPtr.Zero);
                            IntPtr hdcDest = CreateCompatibleDC(hdcSrc);
                            IntPtr hBitmap = CreateCompatibleBitmap(hdcSrc, screenW, screenH);
                            IntPtr hOld = SelectObject(hdcDest, hBitmap);

                            BitBlt(hdcDest, 0, 0, screenW, screenH, hdcSrc, 0, 0, SRCCOPY);

                            // Draw system mouse cursor onto captured frame
                            try
                            {
                                if (GetCursorInfo(out pci) && pci.flags == CURSOR_SHOWING)
                                {
                                    DrawIcon(hdcDest, pci.ptScreenPos.X, pci.ptScreenPos.Y, pci.hCursor);
                                }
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

                                if (needDispose)
                                {
                                    sendBmp.Dispose();
                                }

                                byte[] frameData = ms.ToArray();
                                int frameLen = frameData.Length;

                                // Header: 4 bytes big endian length
                                byte[] lenHeader = new byte[4];
                                lenHeader[0] = (byte)((frameLen >> 24) & 0xFF);
                                lenHeader[1] = (byte)((frameLen >> 16) & 0xFF);
                                lenHeader[2] = (byte)((frameLen >> 8) & 0xFF);
                                lenHeader[3] = (byte)(frameLen & 0xFF);

                                try
                                {
                                    stream.Write(lenHeader, 0, 4);
                                    stream.Write(frameData, 0, frameLen);
                                    stream.Flush();
                                }
                                catch
                                {
                                    break; // Client disconnected
                                }
                            }

                            int sleepMs = 1000 / Math.Max(1, targetFps);
                            Thread.Sleep(sleepMs);
                        }
                    }

                    Console.WriteLine("CLIENT_DISCONNECTED");
                }
                catch (Exception ex)
                {
                    Console.WriteLine("TCP_ERR: " + ex.Message);
                    Thread.Sleep(500);
                }
            }
        }
        #endregion

        static void Main(string[] args)
        {
            try { SetProcessDPIAware(); } catch { }
            Console.OutputEncoding = Encoding.UTF8;

            UpdateJpegEncoder(75);

            int screenW = GetSystemMetrics(SM_CXSCREEN);
            int screenH = GetSystemMetrics(SM_CYSCREEN);
            Console.WriteLine("SCREEN_RES:" + screenW + "x" + screenH);

            int port = 3001;
            int p;
            if (args.Length > 0 && int.TryParse(args[0], out p))
            {
                port = p;
            }

            StartTcpServer(port);
        }
    }
}
