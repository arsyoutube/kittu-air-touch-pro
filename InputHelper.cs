using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace MobileRemote
{
    class Program
    {
        [DllImport("user32.dll", SetLastError = true)]
        static extern uint SendInput(uint nInputs, INPUT[] pInputs, int cbSize);

        [DllImport("user32.dll")]
        static extern bool GetCursorPos(out POINT lpPoint);

        [DllImport("user32.dll")]
        static extern bool SetCursorPos(int X, int Y);

        [DllImport("user32.dll")]
        static extern void mouse_event(uint dwFlags, int dx, int dy, uint dwData, UIntPtr dwExtraInfo);

        [DllImport("user32.dll")]
        static extern short VkKeyScan(char ch);

        [DllImport("user32.dll")]
        static extern void keybd_event(byte bVk, byte bScan, uint dwFlags, UIntPtr dwExtraInfo);

        [StructLayout(LayoutKind.Sequential)]
        struct POINT
        {
            public int X;
            public int Y;
        }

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

        static void SendMouseRelative(int dx, int dy)
        {
            // Try GetCursorPos + SetCursorPos first
            POINT current;
            if (GetCursorPos(out current))
            {
                SetCursorPos(current.X + dx, current.Y + dy);
            }
            // Also trigger mouse_event for relative listeners
            mouse_event(MOUSEEVENTF_MOVE, dx, dy, 0, UIntPtr.Zero);
        }

        static void MouseClick(string btn)
        {
            switch (btn.ToLower())
            {
                case "left":
                    mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
                    Thread.Sleep(20);
                    mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
                    break;
                case "right":
                    mouse_event(MOUSEEVENTF_RIGHTDOWN, 0, 0, 0, UIntPtr.Zero);
                    Thread.Sleep(20);
                    mouse_event(MOUSEEVENTF_RIGHTUP, 0, 0, 0, UIntPtr.Zero);
                    break;
                case "middle":
                    mouse_event(MOUSEEVENTF_MIDDLEDOWN, 0, 0, 0, UIntPtr.Zero);
                    Thread.Sleep(20);
                    mouse_event(MOUSEEVENTF_MIDDLEUP, 0, 0, 0, UIntPtr.Zero);
                    break;
                case "double":
                    mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
                    mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
                    Thread.Sleep(50);
                    mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
                    mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
                    break;
            }
        }

        static void MouseDown(string btn)
        {
            if (btn.Equals("left", StringComparison.OrdinalIgnoreCase))
                mouse_event(MOUSEEVENTF_LEFTDOWN, 0, 0, 0, UIntPtr.Zero);
            else if (btn.Equals("right", StringComparison.OrdinalIgnoreCase))
                mouse_event(MOUSEEVENTF_RIGHTDOWN, 0, 0, 0, UIntPtr.Zero);
            else if (btn.Equals("middle", StringComparison.OrdinalIgnoreCase))
                mouse_event(MOUSEEVENTF_MIDDLEDOWN, 0, 0, 0, UIntPtr.Zero);
        }

        static void MouseUp(string btn)
        {
            if (btn.Equals("left", StringComparison.OrdinalIgnoreCase))
                mouse_event(MOUSEEVENTF_LEFTUP, 0, 0, 0, UIntPtr.Zero);
            else if (btn.Equals("right", StringComparison.OrdinalIgnoreCase))
                mouse_event(MOUSEEVENTF_RIGHTUP, 0, 0, 0, UIntPtr.Zero);
            else if (btn.Equals("middle", StringComparison.OrdinalIgnoreCase))
                mouse_event(MOUSEEVENTF_MIDDLEUP, 0, 0, 0, UIntPtr.Zero);
        }

        static void MouseScroll(int delta)
        {
            mouse_event(MOUSEEVENTF_WHEEL, 0, 0, (uint)delta, UIntPtr.Zero);
        }

        static byte GetVirtualKey(string key)
        {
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
            Thread.Sleep(15);
            keybd_event(vk, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }

        static void SendKeyCombo(string mod, string key)
        {
            byte modVk = GetVirtualKey(mod);
            byte keyVk = GetVirtualKey(key);

            if (modVk == 0 || keyVk == 0) return;

            keybd_event(modVk, 0, 0, UIntPtr.Zero);
            Thread.Sleep(10);
            keybd_event(keyVk, 0, 0, UIntPtr.Zero);
            Thread.Sleep(20);
            keybd_event(keyVk, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
            Thread.Sleep(10);
            keybd_event(modVk, 0, KEYEVENTF_KEYUP, UIntPtr.Zero);
        }

        static void TypeUnicodeChar(char c)
        {
            INPUT[] inputs = new INPUT[2];
            inputs[0].type = 1; // INPUT_KEYBOARD
            inputs[0].u.ki.wVk = 0;
            inputs[0].u.ki.wScan = (ushort)c;
            inputs[0].u.ki.dwFlags = KEYEVENTF_UNICODE;

            inputs[1].type = 1; // INPUT_KEYBOARD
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
                Thread.Sleep(6);
            }
        }

        static void Main(string[] args)
        {
            Console.OutputEncoding = Encoding.UTF8;
            Console.WriteLine("READY");

            string line;
            while ((line = Console.ReadLine()) != null)
            {
                line = line.Trim();
                if (string.IsNullOrEmpty(line)) continue;
                if (line == "exit" || line == "quit") break;

                try
                {
                    string[] parts = line.Split(new char[] { ' ' }, 3);
                    string cmd = parts[0].ToLower();

                    switch (cmd)
                    {
                        case "m": // Relative move: m <dx> <dy>
                            if (parts.Length >= 3)
                            {
                                int dx = int.Parse(parts[1]);
                                int dy = int.Parse(parts[2]);
                                SendMouseRelative(dx, dy);
                            }
                            break;

                        case "c": // Click: c <left|right|middle|double>
                            if (parts.Length >= 2)
                            {
                                MouseClick(parts[1]);
                            }
                            break;

                        case "d": // Mouse Down: d <left|right|middle>
                            if (parts.Length >= 2)
                            {
                                MouseDown(parts[1]);
                            }
                            break;

                        case "u": // Mouse Up: u <left|right|middle>
                            if (parts.Length >= 2)
                            {
                                MouseUp(parts[1]);
                            }
                            break;

                        case "s": // Scroll: s <delta>
                            if (parts.Length >= 2)
                            {
                                int delta = int.Parse(parts[1]);
                                MouseScroll(delta);
                            }
                            break;

                        case "k": // Key: k <KEY_NAME>
                            if (parts.Length >= 2)
                            {
                                byte vk = GetVirtualKey(parts[1]);
                                SendKey(vk);
                            }
                            break;

                        case "combo": // Combo: combo <modifier> <key>
                            if (parts.Length >= 3)
                            {
                                SendKeyCombo(parts[1], parts[2]);
                            }
                            break;

                        case "t": // Text: t <text>
                            if (parts.Length >= 2)
                            {
                                string text = line.Substring(2);
                                SendText(text);
                            }
                            break;

                        default:
                            break;
                    }
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("ERR: " + ex.Message);
                }
            }
        }
    }
}
