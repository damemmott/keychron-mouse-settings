using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Threading;

namespace KeychronDpi
{
    /// <summary>
    /// Everything that makes macros actually happen:
    ///  - a low-level mouse hook that fires a macro instead of the button it
    ///    swallows (that is what "assigning" a macro means here),
    ///  - a low-level keyboard hook used only while recording,
    ///  - a worker that plays a macro's steps back with SendInput-style events.
    ///
    /// Both hooks live on the UI thread's message loop, which is why playback
    /// never runs there: the worker thread does the sleeping and the injecting.
    /// </summary>
    internal static class MacroEngine
    {
        public const int ButtonLeft = 1;
        public const int ButtonRight = 2;
        public const int ButtonMiddle = 3;
        public const int ButtonBack = 4;      // X1, the rear side button
        public const int ButtonForward = 5;   // X2, the front side button

        private const int WH_MOUSE_LL = 14;
        private const int WH_KEYBOARD_LL = 13;

        private const int WM_KEYDOWN = 0x0100;
        private const int WM_KEYUP = 0x0101;
        private const int WM_SYSKEYDOWN = 0x0104;
        private const int WM_SYSKEYUP = 0x0105;

        private const int WM_MBUTTONDOWN = 0x0207;
        private const int WM_MBUTTONUP = 0x0208;
        private const int WM_XBUTTONDOWN = 0x020B;
        private const int WM_XBUTTONUP = 0x020C;

        private const byte VK_ESCAPE = 0x1B;

        /// <summary>Stamps our own injected events so recording never captures
        /// a macro playing itself back.</summary>
        private static readonly UIntPtr Marker = (UIntPtr)0x4B434852; // "KCHR"

        private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

        private static IntPtr _mouseHook;
        private static HookProc _mouseProc;      // rooted: GC must not collect it
        private static Func<int, bool> _onButton;

        private static IntPtr _keyHook;
        private static HookProc _keyProc;
        private static Action<MacroStep> _onStep;
        private static Action _onStop;
        private static int _recording;

        private static int _playing;

        [DllImport("user32.dll")]
        private static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);

        [DllImport("user32.dll")]
        private static extern IntPtr UnhookWindowsHookEx(IntPtr hhk);

        [DllImport("user32.dll")]
        private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

        [DllImport("kernel32.dll")]
        private static extern IntPtr GetModuleHandle(string lpModuleName);

        [StructLayout(LayoutKind.Sequential)]
        private struct KBDLLHOOKSTRUCT
        {
            public uint vkCode;
            public uint scanCode;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct MSLLHOOKSTRUCT
        {
            public POINT pt;
            public uint mouseData;
            public uint flags;
            public uint time;
            public IntPtr dwExtraInfo;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct POINT
        {
            public int x;
            public int y;
        }

        // ------------------------------------------------------------ playback

        public static bool Playing
        {
            get { return _playing != 0; }
        }

        public static bool Recording
        {
            get { return _recording != 0; }
        }

        /// <summary>Plays a macro on a worker thread. Returns false when a
        /// macro is already playing (the trigger is dropped, never queued).</summary>
        public static bool Play(Macro macro)
        {
            if (macro == null || macro.Steps == null || macro.Steps.Count == 0)
                return false;
            if (Interlocked.CompareExchange(ref _playing, 1, 0) != 0)
                return false;

            List<MacroStep> steps = new List<MacroStep>(macro.Steps);
            ThreadPool.QueueUserWorkItem(delegate
            {
                try
                {
                    for (int i = 0; i < steps.Count; i++)
                    {
                        MacroStep step = steps[i];
                        switch (step.Type)
                        {
                            case MacroStepType.KeyDown:
                                keybd_event((byte)step.Code, 0, 0, Marker);
                                break;
                            case MacroStepType.KeyUp:
                                keybd_event((byte)step.Code, 0, 2, Marker);
                                break;
                            case MacroStepType.MouseDown:
                                mouse_event(MouseDownFlag(step.Code), 0, 0, 0, Marker);
                                break;
                            case MacroStepType.MouseUp:
                                mouse_event(MouseUpFlag(step.Code), 0, 0, 0, Marker);
                                break;
                            case MacroStepType.Delay:
                                Thread.Sleep(Math.Max(0, Math.Min(step.Delay, 10000)));
                                break;
                        }
                    }
                }
                finally
                {
                    Interlocked.Exchange(ref _playing, 0);
                }
            });
            return true;
        }

        private static uint MouseDownFlag(int button)
        {
            if (button == ButtonRight) return 0x0008;
            if (button == ButtonMiddle) return 0x0020;
            return 0x0002;
        }

        private static uint MouseUpFlag(int button)
        {
            if (button == ButtonRight) return 0x0010;
            if (button == ButtonMiddle) return 0x0040;
            return 0x0004;
        }

        [DllImport("user32.dll")]
        private static extern void keybd_event(byte vk, byte scan, uint flags, UIntPtr extraInfo);

        [DllImport("user32.dll")]
        private static extern void mouse_event(uint flags, uint dx, uint dy, uint data, UIntPtr extraInfo);

        // -------------------------------------------------------- mouse hook

        /// <summary>Starts watching for the buttons that can carry a macro.
        /// onButton returns true to swallow the event (and its release).</summary>
        public static void InstallMouseHook(Func<int, bool> onButton)
        {
            if (_mouseHook != IntPtr.Zero)
                return;
            _onButton = onButton;
            _mouseProc = MouseHookProc;
            _mouseHook = SetWindowsHookEx(WH_MOUSE_LL, _mouseProc, GetModuleHandle(null), 0);
        }

        public static void RemoveMouseHook()
        {
            if (_mouseHook == IntPtr.Zero)
                return;
            UnhookWindowsHookEx(_mouseHook);
            _mouseHook = IntPtr.Zero;
            _onButton = null;
            _mouseProc = null;
        }

        private static IntPtr MouseHookProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && _onButton != null)
            {
                long message = wParam.ToInt64();
                int button = 0;

                if (message == WM_MBUTTONDOWN || message == WM_MBUTTONUP)
                {
                    button = ButtonMiddle;
                }
                else if (message == WM_XBUTTONDOWN || message == WM_XBUTTONUP)
                {
                    // For WH_MOUSE_LL the X-button id is HIWORD(mouseData),
                    // not part of the message itself.
                    MSLLHOOKSTRUCT data = (MSLLHOOKSTRUCT)Marshal.PtrToStructure(
                        lParam, typeof(MSLLHOOKSTRUCT));
                    int which = (int)((data.mouseData >> 16) & 0xFFFF);
                    button = which == 1 ? ButtonBack : ButtonForward;
                }

                if (button != 0 && _onButton(button))
                    return (IntPtr)1;
            }
            return CallNextHookEx(_mouseHook, nCode, wParam, lParam);
        }

        // ----------------------------------------------------- keyboard hook

        public static bool StartRecording(Action<MacroStep> onStep, Action onStop)
        {
            if (_recording != 0)
                return false;
            _onStep = onStep;
            _onStop = onStop;
            _keyProc = KeyHookProc;
            _keyHook = SetWindowsHookEx(WH_KEYBOARD_LL, _keyProc, GetModuleHandle(null), 0);
            if (_keyHook == IntPtr.Zero)
            {
                _onStep = null;
                _onStop = null;
                _keyProc = null;
                return false;
            }
            Interlocked.Exchange(ref _recording, 1);
            return true;
        }

        public static void StopRecording()
        {
            if (_recording == 0)
                return;
            Interlocked.Exchange(ref _recording, 0);
            if (_keyHook != IntPtr.Zero)
            {
                UnhookWindowsHookEx(_keyHook);
                _keyHook = IntPtr.Zero;
            }
            Action stop = _onStop;
            _onStep = null;
            _onStop = null;
            _keyProc = null;
            if (stop != null)
                stop();
        }

        private static IntPtr KeyHookProc(int nCode, IntPtr wParam, IntPtr lParam)
        {
            if (nCode >= 0 && _recording != 0)
            {
                KBDLLHOOKSTRUCT data = (KBDLLHOOKSTRUCT)Marshal.PtrToStructure(
                    lParam, typeof(KBDLLHOOKSTRUCT));

                // Never record what we just played back.
                if (data.dwExtraInfo.ToInt64() != 0x4B434852L)
                {
                    long message = wParam.ToInt64();
                    bool isDown = message == WM_KEYDOWN || message == WM_SYSKEYDOWN;
                    bool isUp = message == WM_KEYUP || message == WM_SYSKEYUP;

                    if (isDown && data.vkCode == VK_ESCAPE)
                    {
                        // Esc stops recording and is not part of the macro.
                        StopRecording();
                        return (IntPtr)1;
                    }

                    if ((isDown || isUp) && _onStep != null)
                    {
                        MacroStepType type = isDown ? MacroStepType.KeyDown : MacroStepType.KeyUp;
                        _onStep(new MacroStep(type, (int)data.vkCode, 0));
                    }

                    // Swallow, so a recording session never types into whatever
                    // happens to have focus.
                    return (IntPtr)1;
                }
            }
            return CallNextHookEx(_keyHook, nCode, wParam, lParam);
        }
    }
}
