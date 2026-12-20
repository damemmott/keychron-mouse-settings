using System;
using System.Drawing;
using System.Threading;
using System.Windows.Forms;
using Microsoft.Win32;

namespace KeychronDpi
{
    internal static class Config
    {
        private const string SubKey = @"Software\KeychronDpi";
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string RunName = "KeychronDpi";
        private static readonly int[] DefaultPresets = new int[] { 400, 800, 1600, 3200, 6400 };

        public static int[] LoadPresets()
        {
            int[] values = new int[5];
            Array.Copy(DefaultPresets, values, 5);
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SubKey))
                {
                    if (key == null)
                        return values;
                    for (int i = 0; i < 5; i++)
                    {
                        object raw = key.GetValue("Preset" + i);
                        if (raw is int)
                        {
                            int value = (int)raw;
                            if (value >= 50 && value <= 60000)
                                values[i] = value;
                        }
                    }
                }
            }
            catch (Exception)
            {
            }
            return values;
        }

        /// <summary>
        /// Reads Preset0-4 as stored. Returns false when the registry has none
        /// of them, so a caller that is adopting these values never replaces
        /// real data with the built-in defaults just because a key is absent.
        /// </summary>
        public static bool TryLoadPresets(out int[] values)
        {
            values = null;
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SubKey))
                {
                    if (key == null)
                        return false;

                    int[] found = new int[5];
                    bool any = false;
                    for (int i = 0; i < 5; i++)
                    {
                        object raw = key.GetValue("Preset" + i);
                        if (!(raw is int))
                            continue;
                        int value = (int)raw;
                        if (value < 50 || value > 60000)
                            continue;
                        found[i] = value;
                        any = true;
                    }
                    if (!any)
                        return false;

                    // A partially populated key still counts: fill the gaps.
                    for (int i = 0; i < 5; i++)
                    {
                        if (found[i] == 0)
                            found[i] = DefaultPresets[i];
                    }
                    values = found;
                    return true;
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static void SavePreset(int index, int value)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(SubKey))
                {
                    if (key != null)
                        key.SetValue("Preset" + index, value, RegistryValueKind.DWord);
                }
            }
            catch (Exception)
            {
            }
        }

        public static bool StartWithWindows
        {
            get
            {
                try
                {
                    using (RegistryKey key = Registry.CurrentUser.OpenSubKey(RunKey))
                    {
                        return key != null && key.GetValue(RunName) != null;
                    }
                }
                catch (Exception)
                {
                    return false;
                }
            }
            set
            {
                // CreateSubKey, not OpenSubKey: a missing Run key used to make
                // this silently do nothing (found by the sanity suite on a
                // clean machine).
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(RunKey))
                {
                    if (key == null)
                        return;
                    if (value)
                        key.SetValue(RunName, "\"" + Application.ExecutablePath + "\" --tray");
                    else
                        key.DeleteValue(RunName, false);
                }
            }
        }

        public static bool TryLoadWindowPosition(out Point point)
        {
            point = Point.Empty;
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(SubKey))
                {
                    if (key == null)
                        return false;
                    object x = key.GetValue("WindowX");
                    object y = key.GetValue("WindowY");
                    if (!(x is int) || !(y is int))
                        return false;
                    point = new Point((int)x, (int)y);
                    return true;
                }
            }
            catch (Exception)
            {
                return false;
            }
        }

        public static void SaveWindowPosition(Point point)
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.CreateSubKey(SubKey))
                {
                    if (key == null)
                        return;
                    key.SetValue("WindowX", point.X, RegistryValueKind.DWord);
                    key.SetValue("WindowY", point.Y, RegistryValueKind.DWord);
                }
            }
            catch (Exception)
            {
            }
        }
    }

    internal sealed class DarkColorTable : ProfessionalColorTable
    {
        public override Color ToolStripDropDownBackground { get { return Theme.Card; } }
        public override Color ImageMarginGradientBegin { get { return Theme.Card; } }
        public override Color ImageMarginGradientMiddle { get { return Theme.Card; } }
        public override Color ImageMarginGradientEnd { get { return Theme.Card; } }
        public override Color MenuBorder { get { return Theme.Line; } }
        public override Color MenuItemBorder { get { return Theme.CardHover; } }
        public override Color MenuItemSelected { get { return Theme.CardHover; } }
        public override Color SeparatorDark { get { return Theme.Line; } }
        public override Color SeparatorLight { get { return Theme.Line; } }
        public override Color CheckBackground { get { return Theme.AccentDim; } }
        public override Color CheckSelectedBackground { get { return Theme.AccentDim; } }
        public override Color CheckPressedBackground { get { return Theme.AccentDim; } }
    }

    internal sealed class DarkRenderer : ToolStripProfessionalRenderer
    {
        public DarkRenderer() : base(new DarkColorTable())
        {
            RoundedEdges = false;
        }

        protected override void OnRenderItemText(ToolStripItemTextRenderEventArgs e)
        {
            e.TextColor = e.Item.Enabled ? Theme.Text : Theme.Muted;
            base.OnRenderItemText(e);
        }

        protected override void OnRenderArrow(ToolStripArrowRenderEventArgs e)
        {
            e.ArrowColor = Theme.Muted;
            base.OnRenderArrow(e);
        }
    }

    internal sealed class TrayApp : ApplicationContext
    {
        private readonly NotifyIcon _tray;
        private readonly MainForm _form;
        private readonly KeychronMouse _mouse = new KeychronMouse();
        private readonly object _io = new object();
        private readonly System.Threading.Timer _applyTimer;
        private readonly System.Windows.Forms.Timer _retryTimer;
        private readonly System.Windows.Forms.Timer _pollTimer;
        private readonly EventWaitHandle _showEvent;
        private readonly Thread _showThread;

        private int[] _presets;
        private readonly Profiles _profiles;
        private int _pendingDpi = -1;
        private MouseState _lastState;
        private bool _busy;
        private bool _disconnected = true;
        private bool _exiting;
        private bool _positionRestored;

        public TrayApp(bool startHidden)
        {
            _profiles = new Profiles();
            _presets = _profiles.Active.Presets;

            _form = new MainForm(_profiles);
            _form.SetPresets(_presets);
            _form.StartupChecked = Config.StartWithWindows;
            _form.DpiCommitted += OnDpiCommitted;
            _form.RefreshRequested += delegate { Refresh(true); };
            _form.PresetRightClicked += OnPresetRightClicked;
            _form.StartupChanged += OnStartupChanged;
            _form.HiddenToTray += delegate { _form.ShowHintOnce(_tray); };
            _form.DeviceChanged += OnDeviceChanged;
            _form.ActiveProfileChanged += OnActiveProfileChanged;

            // Buttons bound to a macro play it from here; unbound buttons are
            // passed straight through, so the mouse behaves normally.
            MacroEngine.InstallMouseHook(OnMouseButton);

            _tray = new NotifyIcon();
            _tray.Icon = AppIcon.Get();
            _tray.Text = "Keychron DPI";
            _tray.Visible = true;
            _tray.MouseClick += delegate(object sender, MouseEventArgs e)
            {
                if (e.Button != MouseButtons.Left)
                    return;
                if (_form.Visible)
                    HideWindow();
                else
                    ShowWindow();
            };

            BuildMenu();

            _applyTimer = new System.Threading.Timer(OnApplyTimer, null, Timeout.Infinite, Timeout.Infinite);

            _retryTimer = new System.Windows.Forms.Timer();
            _retryTimer.Interval = 4000;
            _retryTimer.Tick += delegate
            {
                if (_busy)
                    return;
                Refresh(false);
                if (!_disconnected)
                    _retryTimer.Stop();
            };

            _pollTimer = new System.Windows.Forms.Timer();
            _pollTimer.Interval = 3000;
            _pollTimer.Tick += delegate
            {
                // Poll even while the window is hidden so the tray tooltip can
                // report a fresh battery level on hover.
                if (!_busy && !_disconnected && _pendingDpi < 0 && !_form.IsEditing)
                    Refresh(false);
            };
            _pollTimer.Start();

            _showEvent = new EventWaitHandle(false, EventResetMode.AutoReset, "KeychronDpiTray.Show");
            _showThread = new Thread(delegate()
            {
                while (true)
                {
                    if (!_showEvent.WaitOne(1000))
                    {
                        if (_exiting)
                            return;
                        continue;
                    }
                    if (_exiting)
                        return;
                    Post(delegate { ShowWindow(); });
                }
            });
            _showThread.IsBackground = true;
            _showThread.Start();

            if (!startHidden)
                ShowWindow();

            Refresh(false);
        }

        // ------------------------------------------------------------- window

        private void ShowWindow()
        {
            if (!_form.Visible)
            {
                if (!_positionRestored)
                {
                    _positionRestored = true;
                    _form.RestorePosition();
                }
                _form.Show();
            }
            if (_form.WindowState == FormWindowState.Minimized)
                _form.WindowState = FormWindowState.Normal;
            _form.Activate();
            _form.BringToFront();
        }

        private void HideWindow()
        {
            if (!_form.Visible)
                return;
            Config.SaveWindowPosition(_form.Location);
            _form.Hide();
        }

        // ------------------------------------------------------------- device

        private void OnDeviceChanged()
        {
            _retryTimer.Stop();
            _retryTimer.Interval = 700;
            _retryTimer.Start();
        }

        private void Refresh(bool user)
        {
            if (_busy)
                return;
            _busy = true;

            ThreadPool.QueueUserWorkItem(delegate
            {
                MouseState state = null;
                string error = null;
                lock (_io)
                {
                    try
                    {
                        if (!_mouse.IsOpen)
                            _mouse.Open();
                        state = _mouse.ReadState();
                    }
                    catch (Exception ex)
                    {
                        error = ex.Message;
                        _mouse.Close();
                    }
                }

                Post(delegate
                {
                    _busy = false;
                    if (state != null)
                    {
                        _disconnected = false;
                        _retryTimer.Stop();
                        _lastState = state;
                        if (_pendingDpi < 0)
                        {
                            _form.ApplyState(state);
                            UpdateTrayText(state);
                        }
                    }
                    else
                    {
                        _disconnected = true;
                        SetTrayText("Keychron DPI - mouse not found");
                        _form.ShowDisconnected(error);
                        ScheduleRetry();
                    }
                });
            });
        }

        private void ScheduleRetry()
        {
            _retryTimer.Stop();
            _retryTimer.Interval = 1500;
            _retryTimer.Start();
        }

        // --------------------------------------------------------------- dpi

        private void OnDpiCommitted(int dpi)
        {
            _pendingDpi = dpi;
            _applyTimer.Change(350, Timeout.Infinite);
        }

        private void OnApplyTimer(object state)
        {
            int dpi;
            lock (_io)
            {
                dpi = _pendingDpi;
                _pendingDpi = -1;
            }
            if (dpi < 0)
                return;

            MouseState result = null;
            string error = null;
            lock (_io)
            {
                try
                {
                    if (!_mouse.IsOpen)
                        _mouse.Open();
                    result = _mouse.SetDpi(dpi);
                }
                catch (Exception ex)
                {
                    error = ex.Message;
                    _mouse.Close();
                }
            }

            Post(delegate
            {
                if (result != null)
                {
                    _disconnected = false;
                    _retryTimer.Stop();
                    _lastState = result;
                    _form.ApplyState(result);
                    UpdateTrayText(result);
                }
                else
                {
                    _disconnected = true;
                    _form.FlashError(error);
                    ScheduleRetry();
                }
            });
        }

        private void OnPresetRightClicked(int index)
        {
            if (_lastState == null || !_lastState.Connected)
                return;
            int value = _lastState.Dpi;
            _presets[index] = value;
            Config.SavePreset(index, value);
            _profiles.Save();   // _presets is the active profile's own array
            _form.SetPresetValue(index, value);
            BuildMenu();
        }

        /// <summary>A profile was selected, added, renamed or deleted: its
        /// presets become the live ones, in the UI, the registry and the menu.</summary>
        private void OnActiveProfileChanged(int index)
        {
            _presets = _profiles.Active.Presets;
            for (int i = 0; i < _presets.Length; i++)
                Config.SavePreset(i, _presets[i]);
            _form.SetPresets(_presets);
            BuildMenu();
        }

        /// <summary>Mouse hook: true swallows the button (and its release).</summary>
        private bool OnMouseButton(int button)
        {
            Profile profile = _profiles.Active;
            int index = profile.AssignmentFor(button);
            if (index < 0 || index >= profile.Macros.Count)
                return false;
            MacroEngine.Play(profile.Macros[index]);
            return true;
        }

        private void OnStartupChanged(bool enabled)
        {
            try
            {
                Config.StartWithWindows = enabled;
            }
            catch (Exception ex)
            {
                _form.FlashError("Could not change startup: " + ex.Message);
            }
            BuildMenu();
        }

        private void UpdateTrayText(MouseState state)
        {
            string text = "Keychron DPI - " + state.Dpi + " DPI";
            if (state.Battery >= 0)
                text += " - " + state.Battery + "%" + (state.Charging ? " charging" : "");
            if (text.Length > 63)
                text = text.Substring(0, 63);
            _tray.Text = text;
        }

        private void SetTrayText(string text)
        {
            if (text.Length > 63)
                text = text.Substring(0, 63);
            _tray.Text = text;
        }

        // --------------------------------------------------------------- menu

        private void BuildMenu()
        {
            ContextMenuStrip menu = new ContextMenuStrip();
            menu.Renderer = new DarkRenderer();
            menu.ShowImageMargin = false;
            menu.ForeColor = Theme.Text;
            menu.BackColor = Theme.Card;

            ToolStripMenuItem open = new ToolStripMenuItem("Open Keychron DPI");
            open.Font = new Font(menu.Font, FontStyle.Bold);
            open.Click += delegate { ShowWindow(); };
            menu.Items.Add(open);
            menu.Items.Add(new ToolStripSeparator());

            for (int i = 0; i < 5; i++)
            {
                int index = i;
                ToolStripMenuItem item = new ToolStripMenuItem(Draw.Dpi(_presets[i]) + " DPI");
                item.Click += delegate { ApplyPreset(index); };
                menu.Items.Add(item);
            }

            menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem startup = new ToolStripMenuItem("Start with Windows");
            startup.Checked = Config.StartWithWindows;
            startup.Click += delegate { OnStartupChanged(!Config.StartWithWindows); };
            menu.Items.Add(startup);

            menu.Items.Add(new ToolStripSeparator());
            ToolStripMenuItem exit = new ToolStripMenuItem("Exit");
            exit.Click += delegate { ExitApp(); };
            menu.Items.Add(exit);

            ContextMenuStrip old = _tray.ContextMenuStrip;
            _tray.ContextMenuStrip = menu;
            if (old != null)
                old.Dispose();
        }

        private void ApplyPreset(int index)
        {
            if (_lastState == null || !_lastState.Connected)
            {
                ShowWindow();
                Refresh(true);
                return;
            }

            int value = _presets[index];
            if (value < _lastState.Min) value = _lastState.Min;
            if (value > _lastState.Max) value = _lastState.Max;
            value = _mouse.SnapDpi(value);

            _form.SetDpiValue(value);
            OnDpiCommitted(value);
        }

        // -------------------------------------------------------------- exit

        private void ExitApp()
        {
            _exiting = true;
            try
            {
                _showEvent.Set();
            }
            catch (Exception)
            {
            }
            _tray.Visible = false;
            Config.SaveWindowPosition(_form.Location);
            _form.AllowClose();
            _form.Close();
            ExitThread();
        }

        private void Post(MethodInvoker action)
        {
            try
            {
                if (_form.IsDisposed)
                    return;
                IntPtr handle = _form.Handle;
                _form.BeginInvoke(action);
            }
            catch (Exception)
            {
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                if (_tray != null)
                {
                    _tray.Visible = false;
                    _tray.Dispose();
                }
                if (_applyTimer != null)
                    _applyTimer.Dispose();
                if (_retryTimer != null)
                    _retryTimer.Dispose();
                if (_pollTimer != null)
                    _pollTimer.Dispose();
                MacroEngine.StopRecording();
                MacroEngine.RemoveMouseHook();
                if (_showEvent != null)
                    _showEvent.Close();
                _mouse.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    internal static class Program
    {
#if DIAG
        private static void Main(string[] args)
        {
            Environment.ExitCode = Diag.Run(args);
        }
#else
        [STAThread]
        private static void Main(string[] args)
        {
            bool startHidden = false;
            for (int i = 0; i < args.Length; i++)
            {
                if (string.Equals(args[i], "--tray", StringComparison.OrdinalIgnoreCase))
                    startHidden = true;
            }

            bool created;
            using (Mutex mutex = new Mutex(true, "KeychronDpiTray.SingleInstance", out created))
            {
                if (!created)
                {
                    try
                    {
                        using (EventWaitHandle show = EventWaitHandle.OpenExisting("KeychronDpiTray.Show"))
                            show.Set();
                    }
                    catch (Exception)
                    {
                    }
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);

                TrayApp app = new TrayApp(startHidden);
                Application.Run(app);
                GC.KeepAlive(mutex);
            }
        }
#endif
    }
}
