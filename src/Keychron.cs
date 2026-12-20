using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;

namespace KeychronDpi
{
    internal enum MouseProtocol
    {
        None,
        Keychron1k,
        Keychron8k,
        Keychron4k
    }

    internal sealed class MouseState
    {
        public bool Connected;
        public string Name = "Keychron mouse";
        public string Connection = "";
        public int Dpi = 800;
        public int Min = 50;
        public int Max = 40000;
        public int Step = 50;
        public int Stage;
        public int StageCount = 5;
        public int Battery = -1;
        public bool Charging;
        public string Error = "";
    }

    internal sealed class MouseModel
    {
        public readonly int ProductId;
        public readonly string Name;
        public readonly int Min;
        public readonly int Max;

        public MouseModel(int productId, string name, int min, int max)
        {
            ProductId = productId;
            Name = name;
            Min = min;
            Max = max;
        }
    }

    /// <summary>
    /// Keychron mouse configuration over HID. Implements the three protocols
    /// Keychron Launcher speaks to mice:
    ///   0xFFC1  "8k"  63-byte command report 0xB3 / answer 0xB4,
    ///                 20-byte settings report 0xB5 / answer 0xB6
    ///   0x008C  "1k"  20-byte feature report 0x51
    ///   0xFF0A  "4k"  64-byte report 0, Nordic framing with 0xA1 checksum
    /// The DPI packet itself is shared: command 0x40, active stage in bytes 1-3,
    /// five 16-bit stages from byte 4, stage count in byte 14.
    /// </summary>
    internal sealed class KeychronMouse : IDisposable
    {
        public const ushort KeychronVendorId = 0x3434;

        private const byte CommandReport = 0xB3;
        private const byte CommandAnswer = 0xB4;
        private const byte SettingsReport = 0xB5;
        private const byte SettingsAnswer = 0xB6;
        private const byte StatusCommand = 0x06;

        private const byte FeatureReport1k = 0x51;
        private const byte Identity1k = 0x06;
        private const byte Status1k = 0x07;

        private const byte SetDpiCommand = 0x40;
        private const byte WriteXyCommand = 0x48;
        private const byte ReadXyCommand = 0x49;

        private HidConnection _conn;
        private MouseProtocol _protocol = MouseProtocol.None;

        private ushort _pid;
        private int _identityPid = -1;
        private string _product = "";
        private string _name = "Keychron mouse";
        private int _workMode;

        private readonly int[] _stages = new int[5];
        private readonly int[] _levels = new int[3];
        private readonly int[] _stagesY = new int[5];
        private int _xyEnable = 0xFF;
        private bool _hasXy;
        private int _stageCount = 5;
        private int _activeStage;
        private int _flags;
        private int[] _featureFlags = new int[4];

        private int _battery = -1;
        private bool _charging;
        private int _connectedPid = -1;

        // 4k only: fields that must be written back unchanged with the DPI block.
        private int _flags4k;
        private int _polling4k;
        private int _lod4k;
        private int _sleep50;
        private int _sleep52;
        private int _debounce;
        private bool _route4k;

        public int Min = 50;
        public int Max = 40000;
        public int Step = 50;
        public string LastError = "";
        public byte[] DebugStatus = new byte[0];
        public byte[] DebugVersion = new byte[0];
        public byte[] DebugPairing = new byte[0];

        public bool IsOpen { get { return _conn != null && _conn.IsOpen; } }
        public MouseProtocol Protocol { get { return _protocol; } }
        public string Name { get { return _name; } }
        public ushort ProductId { get { return _pid; } }

        public void Open()
        {
            Close();
            LastError = "";

            List<HidInterface> all = HidEnum.Find(KeychronVendorId);
            HidInterface best = null;
            int bestRank = 99;

            foreach (HidInterface it in all)
            {
                int rank = Rank(it.UsagePage);
                if (rank >= bestRank || rank >= 99)
                    continue;
                if (it.Usage != 1)
                    continue;
                if (rank == 0 && (it.InLen < 64 || it.OutLen < 64))
                    continue;
                if (rank == 1 && it.FeatureLen < 21)
                    continue;
                if (rank == 2 && (it.InLen < 64 || it.OutLen < 64))
                    continue;
                best = it;
                bestRank = rank;
            }

            if (best == null)
            {
                LastError = "No Keychron mouse detected. Plug it in or wake it.";
                throw new IOException(LastError);
            }

            _protocol = best.UsagePage == 0xFFC1 ? MouseProtocol.Keychron8k
                : best.UsagePage == 0x8C ? MouseProtocol.Keychron1k
                : MouseProtocol.Keychron4k;
            _pid = best.ProductId;
            _product = best.Product;

            _conn = new HidConnection(best.Path, best.InLen, best.OutLen);

            if (_protocol == MouseProtocol.Keychron8k)
            {
                Min = 50; Max = 30000; Step = 50;
                ReadIdentity8k();
            }
            else if (_protocol == MouseProtocol.Keychron1k)
            {
                Min = 100; Max = 26000; Step = 50;
                ReadIdentity1k();
            }
            else
            {
                Min = 100; Max = 26000; Step = 50;
                ReadIdentity4k();
            }

            ApplyModel();
        }

        public void Close()
        {
            if (_conn != null)
            {
                _conn.Dispose();
                _conn = null;
            }
            _protocol = MouseProtocol.None;
            _pid = 0;
            _identityPid = -1;
            _connectedPid = -1;
            _product = "";
            _name = "Keychron mouse";
            _workMode = 0;
            _stageCount = 5;
            _activeStage = 0;
            _battery = -1;
            _charging = false;
            _route4k = false;
            _hasXy = false;
            _xyEnable = 0xFF;
        }

        public void Dispose()
        {
            Close();
        }

        // ---------------------------------------------------------------- state

        public MouseState ReadState()
        {
            if (!IsOpen)
                throw new IOException("The mouse is not connected.");

            if (_protocol == MouseProtocol.Keychron8k)
                ReadState8k();
            else if (_protocol == MouseProtocol.Keychron1k)
                ReadState1k();
            else
                ReadState4k();

            MouseState state = new MouseState();
            state.Connected = true;
            state.Name = _name;
            state.Connection = ConnectionLabel();
            state.Dpi = _stages[_activeStage] > 0 ? _stages[_activeStage] : 800;
            state.Min = Min;
            state.Max = Max;
            state.Step = Step;
            state.Stage = _activeStage;
            state.StageCount = _stageCount;
            state.Battery = _battery;
            state.Charging = _charging;
            return state;
        }

        public MouseState SetDpi(int dpi)
        {
            if (!IsOpen)
                throw new IOException("The mouse is not connected.");

            dpi = SnapDpi(dpi);
            if (dpi == _stages[_activeStage])
                return ReadState();

            if (_protocol == MouseProtocol.Keychron4k)
            {
                _stages[_activeStage] = dpi;
                Write4kDpi();
            }
            else
            {
                _stages[_activeStage] = dpi;
                WriteDpiPacket();
            }

            MouseState state = ReadState();
            if (state.Dpi != dpi)
                throw new IOException("The mouse kept " + state.Dpi + " DPI instead of " + dpi + ".");
            return state;
        }

        public int SnapDpi(int value)
        {
            if (value < Min) value = Min;
            if (value > Max) value = Max;
            if (Step < 1) Step = 1;
            int steps = (int)Math.Round((value - Min) / (double)Step);
            int snapped = Min + steps * Step;
            if (snapped > Max) snapped -= Step;
            if (snapped < Min) snapped = Min;
            return snapped;
        }

        // ------------------------------------------------------------- identity

        private void ReadIdentity8k()
        {
            try
            {
                byte[] version = Query8k(SettingsReport, new byte[] { 0x02 }, 20, SettingsAnswer, 0x02, 1500);
                DebugVersion = version;
                if (version.Length > 15)
                {
                    _workMode = version[9] & 0x07;
                    _identityPid = U16(version, 5);
                    _featureFlags = new int[] { version[11], version[12], version[13], version[15] };
                }

                // Behind a receiver the version answer names the receiver, so ask the
                // receiver which mouse is paired with it (0x03).
                if (_workMode == 1)
                {
                    try
                    {
                        byte[] paired = Query8k(SettingsReport, new byte[] { 0x03 }, 20, SettingsAnswer, 0x03, 1200);
                        DebugPairing = paired;
                        int count = Math.Min(paired.Length > 1 ? paired[1] : 0, (paired.Length - 2) / 5);
                        for (int entry = 0; entry < count; entry++)
                        {
                            int offset = 2 + entry * 5;
                            if (offset + 4 < paired.Length && paired[offset + 4] == 1)
                            {
                                _connectedPid = U16(paired, offset + 2);
                                break;
                            }
                        }
                    }
                    catch (Exception)
                    {
                    }
                }
            }
            catch (Exception)
            {
                _workMode = IsReceiver(_pid) ? 1 : 0;
            }
        }

        private void ReadIdentity1k()
        {
            try
            {
                byte[] id = FeatureQuery1k(new byte[] { Identity1k });
                _workMode = id[9] & 0x07;
                _identityPid = U16(id, 5);
                int battery = id[10];
                if (battery <= 100) _battery = battery;
                int power = id[11] & 0x03;
                _charging = power == 1 || power == 2;
            }
            catch (Exception)
            {
                _workMode = IsReceiver(_pid) ? 1 : 0;
            }
        }

        private void ReadIdentity4k()
        {
            _route4k = !Is4kMouse(_pid);
            _workMode = _route4k ? 1 : 0;
            MouseModel model = LookupModel(_pid);
            if (model != null)
                _name = model.Name;
        }

        private void ApplyModel()
        {
            MouseModel model = LookupModel(_pid);
            if (model == null && _identityPid > 0)
                model = LookupModel(_identityPid);
            if (model == null && _connectedPid > 0)
                model = LookupModel(_connectedPid);
            if (model != null)
            {
                _name = model.Name;
                Min = model.Min;
                Max = model.Max;
            }
            else if (!string.IsNullOrEmpty(_product))
            {
                _name = _product;
            }
        }

        // ------------------------------------------------------------- status

        private void ReadState8k()
        {
            byte[] s = Query8k(CommandReport, new byte[] { StatusCommand }, 63, CommandAnswer, StatusCommand, 1500);
            DebugStatus = s;
            if (s.Length < 51)
                throw new IOException("The mouse returned a short status report.");
            ParseSettings(s);

            int deviceMax = U16(s, 40);
            int deviceStep = s[42];
            if (_featureFlags[0] != 0 && (_featureFlags[0] & 0x08) != 0)
            {
                if (deviceMax > Min) Max = deviceMax;
                if (deviceStep > 0) Step = deviceStep;
            }

            int battery = s[19] & 0x7F;
            _battery = battery <= 100 ? battery : -1;
            _charging = (s[19] & 0x80) != 0;

            // The G6 HE (and other recent firmware) keeps the real stages in the
            // separate X/Y block and rejects the older 0x40 DPI packet. Prefer
            // 0x49 whenever the mouse answers it.
            ReadXy8k();
        }

        private void ReadXy8k()
        {
            try
            {
                byte[] xy = Query8k(CommandReport, new byte[] { ReadXyCommand }, 63, CommandAnswer, ReadXyCommand, 800);
                if (xy.Length < 38)
                {
                    _hasXy = false;
                    return;
                }

                int count = xy[4] >= 1 && xy[4] <= 5 ? xy[4] : 5;
                _stageCount = count;
                int level = xy[1 + Math.Min(_workMode, 2)];
                _activeStage = Math.Min(level & 0x0F, count - 1);
                for (int i = 0; i < 5; i++)
                {
                    _stages[i] = U16(xy, 5 + i * 2);
                    _stagesY[i] = U16(xy, 21 + i * 2);
                }
                _xyEnable = xy[37];
                _hasXy = true;
            }
            catch (Exception)
            {
                _hasXy = false;
            }
        }

        private void ReadState1k()
        {
            byte[] s = FeatureQuery1k(new byte[] { Status1k });
            ParseSettings(s);
        }

        private void ReadState4k()
        {
            byte[] s = Query4k(Command4k(0x04, 0x81, 0x01), 0x04, 0x01);
            if (s.Length < 55)
                throw new IOException("The mouse returned a short settings report.");

            _flags4k = s[4];
            _polling4k = s[5];
            int mask = s[6];
            int count = 0;
            for (int m = mask; m != 0; m >>= 1)
                count += m & 1;
            _stageCount = count == 0 ? 5 : Math.Min(count, 5);
            _activeStage = Math.Min(s[7], _stageCount - 1);
            for (int i = 0; i < 5; i++)
                _stages[i] = U16(s, 8 + i * 4);
            _lod4k = s[43];
            _sleep50 = U16(s, 50);
            _sleep52 = U16(s, 52);
            _debounce = s[54];
        }

        /// <summary>Bytes 1-17 of the status report are shared by the 8k and 1k protocols.</summary>
        private void ParseSettings(byte[] b)
        {
            if (b.Length < 18)
                throw new IOException("The mouse returned a short status report.");

            for (int i = 0; i < 5; i++)
                _stages[i] = U16(b, 5 + i * 2);

            _flags = b[15];
            int count = b[16];
            _stageCount = count >= 1 && count <= 5 ? count : 5;
            _debounce = b[17];

            for (int i = 0; i < 3; i++)
                _levels[i] = b[2 + i];

            int level = b[2 + Math.Min(_workMode, 2)];
            _activeStage = Math.Min(level & 0x0F, _stageCount - 1);
        }

        private string ConnectionLabel()
        {
            if (_workMode == 0) return "Wired";
            if (_workMode == 1) return "2.4 GHz";
            if (_workMode == 2) return "Bluetooth";
            return IsReceiver(_pid) ? "2.4 GHz" : "Wired";
        }

        // -------------------------------------------------------------- writes

        private void WriteDpiPacket()
        {
            if (_protocol == MouseProtocol.Keychron1k)
            {
                byte[] packet = new byte[20];
                packet[0] = SetDpiCommand;
                packet[1] = (byte)_activeStage;
                packet[2] = (byte)_activeStage;
                packet[3] = (byte)_activeStage;
                for (int i = 0; i < 5; i++)
                    PutU16(packet, 4 + i * 2, _stages[i]);
                packet[14] = (byte)_stageCount;
                FeatureQuery1k(packet);
                return;
            }

            if (_hasXy)
            {
                WriteXyDpi();
                return;
            }

            byte[] legacy = new byte[20];
            legacy[0] = SetDpiCommand;
            legacy[1] = (byte)_activeStage;
            legacy[2] = (byte)_activeStage;
            legacy[3] = (byte)_activeStage;
            for (int i = 0; i < 5; i++)
                PutU16(legacy, 4 + i * 2, _stages[i]);
            legacy[14] = (byte)_stageCount;

            Write8k(SettingsReport, legacy, 20);
            byte[] reply = Drain8k(SettingsAnswer, 700);
            if (reply != null && reply.Length > 1 && reply[0] == 0xE4 && reply[1] != 0)
                throw new IOException("The mouse rejected the DPI command (code " + reply[1] + ").");
        }

        /// <summary>
        /// Command 0x48: the same five stages as X and Y pairs. Only the active
        /// stage changes; its Y value follows X, the others keep their pairs.
        /// </summary>
        private void WriteXyDpi()
        {
            byte[] packet = new byte[63];
            packet[0] = WriteXyCommand;
            packet[1] = (byte)_activeStage;
            packet[2] = (byte)_activeStage;
            packet[3] = (byte)_activeStage;
            packet[4] = (byte)_stageCount;
            for (int i = 0; i < 5; i++)
            {
                PutU16(packet, 5 + i * 2, _stages[i]);
                PutU16(packet, 21 + i * 2, i == _activeStage ? _stages[i] : _stagesY[i]);
            }
            packet[37] = (byte)_xyEnable;

            Write8k(CommandReport, packet, 63);
            byte[] reply = Drain8k(CommandAnswer, 700);
            if (reply != null && reply.Length > 2 && reply[0] == 0xE4 && reply[2] == WriteXyCommand && reply[1] != 0)
                throw new IOException("The mouse rejected the DPI command (code " + reply[1] + ").");
        }

        private void Write4kDpi()
        {
            byte[] packet = new byte[64];
            packet[0] = 0x04;
            packet[2] = 0xB5;
            packet[3] = 0x02;
            packet[4] = (byte)(_flags4k & 0xB1);
            packet[5] = (byte)_polling4k;
            packet[6] = (byte)((1 << _stageCount) - 1);
            packet[7] = (byte)_activeStage;
            for (int i = 0; i < 5; i++)
            {
                PutU16(packet, 8 + i * 4, _stages[i]);
                PutU16(packet, 10 + i * 4, _stages[i]);
            }
            packet[43] = (byte)_lod4k;
            PutU16(packet, 50, _sleep50);
            PutU16(packet, 52, _sleep52);
            packet[54] = (byte)_debounce;
            if (_route4k) packet[0] |= 0x40;
            Query4k(packet, 0x04, 0x02);

            byte[] save = Command4k(0x0A, 0x81, 0x01);
            if (_route4k) save[0] |= 0x40;
            Query4k(save, 0x0A, -1);
        }

        // ----------------------------------------------------------- transport

        private void Write8k(byte report, byte[] payload, int payloadLength)
        {
            byte[] buffer = new byte[payloadLength + 1];
            buffer[0] = report;
            Array.Copy(payload, 0, buffer, 1, Math.Min(payload.Length, payloadLength));
            if (!_conn.Write(buffer))
                throw new IOException("Could not write to the mouse. It may be asleep.");
        }

        private byte[] Query8k(byte report, byte[] payload, int payloadLength, byte answer, byte expect, int timeoutMs)
        {
            Write8k(report, payload, payloadLength);
            DateTime end = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (true)
            {
                int left = (int)(end - DateTime.UtcNow).TotalMilliseconds;
                if (left <= 0)
                    break;
                byte[] data;
                if (!_conn.Read(left, out data))
                    break;
                if (data.Length < 2 || data[0] != answer)
                    continue;
                byte[] result = new byte[data.Length - 1];
                Array.Copy(data, 1, result, 0, result.Length);
                if (result[0] == expect)
                    return result;
            }
            throw new IOException("The mouse did not answer command 0x" + expect.ToString("x2") + ". Wake it and try again.");
        }

        private byte[] Drain8k(byte answer, int timeoutMs)
        {
            DateTime end = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (true)
            {
                int left = (int)(end - DateTime.UtcNow).TotalMilliseconds;
                if (left <= 0)
                    return null;
                byte[] data;
                if (!_conn.Read(left, out data))
                    return null;
                if (data.Length > 0 && data[0] == answer)
                {
                    byte[] result = new byte[data.Length - 1];
                    Array.Copy(data, 1, result, 0, result.Length);
                    return result;
                }
            }
        }

        private byte[] FeatureQuery1k(byte[] payload)
        {
            byte[] write = new byte[21];
            write[0] = FeatureReport1k;
            Array.Copy(payload, 0, write, 1, Math.Min(payload.Length, 20));
            if (!_conn.SetFeature(write))
                throw new IOException("Could not write to the mouse. It may be asleep.");

            for (int attempt = 0; attempt < 5; attempt++)
            {
                Thread.Sleep(attempt == 0 ? 25 : 40);
                byte[] read = new byte[21];
                read[0] = FeatureReport1k;
                if (!_conn.GetFeature(read))
                    continue;
                byte[] result = new byte[20];
                Array.Copy(read, 1, result, 0, 20);
                if (result[0] == payload[0])
                    return result;
            }
            throw new IOException("The mouse did not answer command 0x" + payload[0].ToString("x2") + ". Wake it and try again.");
        }

        private static byte[] Command4k(byte a, byte b, byte c)
        {
            byte[] packet = new byte[64];
            packet[0] = a;
            packet[2] = b;
            packet[3] = c;
            return packet;
        }

        private byte[] Query4k(byte[] packet, byte expectFirst, int expectThird)
        {
            Finish4k(packet);
            if (!_conn.Write(packet))
                throw new IOException("Could not write to the mouse. It may be asleep.");

            DateTime end = DateTime.UtcNow.AddMilliseconds(1500);
            while (true)
            {
                int left = (int)(end - DateTime.UtcNow).TotalMilliseconds;
                if (left <= 0)
                    break;
                byte[] data;
                if (!_conn.Read(left, out data))
                    break;
                if (data.Length < 4)
                    continue;
                if ((data[0] & 0xBF) != expectFirst)
                    continue;
                if (expectThird >= 0 && data[3] != expectThird)
                    continue;
                return data;
            }
            throw new IOException("The mouse did not answer. Wake it and try again.");
        }

        private static void Finish4k(byte[] packet)
        {
            int sum = 0;
            for (int i = 0; i < 63; i++)
                sum += packet[i];
            packet[63] = (byte)((0xA1 - (sum & 0xFF)) & 0xFF);
        }

        // ------------------------------------------------------------- helpers

        private static int Rank(ushort usagePage)
        {
            if (usagePage == 0xFFC1) return 0;
            if (usagePage == 0x008C) return 1;
            if (usagePage == 0xFF0A) return 2;
            return 99;
        }

        private static int U16(byte[] data, int offset)
        {
            if (offset + 1 >= data.Length) return 0;
            return data[offset] | (data[offset + 1] << 8);
        }

        private static void PutU16(byte[] data, int offset, int value)
        {
            data[offset] = (byte)(value & 0xFF);
            data[offset + 1] = (byte)((value >> 8) & 0xFF);
        }

        private static bool IsReceiver(ushort pid)
        {
            switch (pid)
            {
                case 0xD024: case 0xD026: case 0xD027: case 0xD028:
                case 0xD029: case 0xD030: case 0xD031: case 0xD05A:
                case 0xD05B: case 0xD078:
                    return true;
            }
            return false;
        }

        private static bool Is4kMouse(ushort pid)
        {
            switch (pid)
            {
                case 0xD040: case 0xD046: case 0xD03C:
                case 0xD037: case 0xD041: case 0xD045:
                    return true;
            }
            return false;
        }

        public static MouseModel LookupModel(int pid)
        {
            for (int i = 0; i < Models.Length; i++)
            {
                if (Models[i].ProductId == pid)
                    return Models[i];
            }
            return null;
        }

        /// <summary>DPI range per Keychron Launcher's per-model configuration.</summary>
        public static readonly MouseModel[] Models = new MouseModel[]
        {
            new MouseModel(0xD033, "Keychron M3", 100, 26000),
            new MouseModel(0xD035, "Keychron M1", 100, 26000),
            new MouseModel(0xD036, "Keychron M3 Mini", 100, 26000),
            new MouseModel(0xD03B, "Keychron M2", 100, 26000),
            new MouseModel(0xD03D, "Keychron M2 Mini", 100, 26000),
            new MouseModel(0xD03F, "Keychron M6", 100, 26000),
            new MouseModel(0xD043, "Keychron M4", 100, 26000),
            new MouseModel(0xD044, "Keychron M7", 100, 26000),
            new MouseModel(0xD048, "Keychron M5 8K", 50, 30000),
            new MouseModel(0xD049, "Keychron M6 8K", 50, 30000),
            new MouseModel(0xD04A, "Keychron M3 KM", 50, 26000),
            new MouseModel(0xD04C, "Keychron M3 Combo", 50, 12000),
            new MouseModel(0xD04D, "Keychron M2 Mini Combo", 50, 26000),
            new MouseModel(0xD04E, "Keychron M3 Combo", 50, 12000),
            new MouseModel(0xD04F, "Keychron M3 Mini", 50, 12000),
            new MouseModel(0xD050, "Keychron M3 8K", 50, 30000),
            new MouseModel(0xD051, "Keychron M3 Mini 8K", 50, 30000),
            new MouseModel(0xD052, "Keychron M2 8K", 50, 30000),
            new MouseModel(0xD053, "Keychron M4 8K", 50, 30000),
            new MouseModel(0xD054, "Keychron M1 8K", 50, 30000),
            new MouseModel(0xD055, "Keychron M2 Mini 8K", 50, 30000),
            new MouseModel(0xD056, "Keychron M7 8K", 50, 30000),
            new MouseModel(0xD058, "Keychron BM22", 100, 2400),
            new MouseModel(0xD059, "Keychron M1", 100, 26000),
            new MouseModel(0xD060, "Keychron M6", 100, 26000),
            new MouseModel(0xD061, "Keychron BM24", 100, 2400),
            new MouseModel(0xD062, "Keychron BM25", 100, 2400),
            new MouseModel(0xD063, "Keychron BM26", 100, 2400),
            new MouseModel(0xD064, "Keychron M6", 50, 12000),
            new MouseModel(0xD067, "Keychron M6 SE", 50, 12000),
            new MouseModel(0xD068, "Keychron M5", 50, 12000),
            new MouseModel(0xD069, "Keychron M7", 50, 12000),
            new MouseModel(0xD06B, "Keychron LM7", 50, 26000),
            new MouseModel(0xD06C, "Keychron LM7 Ultra", 50, 30000),
            new MouseModel(0xD06D, "Keychron G4", 50, 30000),
            new MouseModel(0xD06E, "Keychron G3", 50, 30000),
            new MouseModel(0xD06F, "Keychron G5", 50, 30000),
            new MouseModel(0xD070, "Keychron BM27", 100, 2400),
            new MouseModel(0xD073, "Keychron M5 SE", 100, 2400),
            new MouseModel(0xD074, "Keychron G3 HE", 50, 30000),
            new MouseModel(0xD075, "Keychron M8", 50, 30000),
            new MouseModel(0xD076, "Keychron M3 V2", 50, 26000),
            new MouseModel(0xD079, "Keychron BM28", 100, 2400),
            new MouseModel(0xD080, "Keychron G4 HE", 50, 30000),
            new MouseModel(0xD082, "Keychron BM28 8K", 50, 6000),
            new MouseModel(0xD083, "Keychron G3 HE", 50, 40000),
            new MouseModel(0xD084, "Keychron T1 HE", 100, 2400),
            new MouseModel(0xD085, "JamesDonkey RSR7 Ultra+", 50, 30000),
            new MouseModel(0xD086, "Keychron G6 HE 8K", 50, 40000),
            new MouseModel(0xD087, "Keychron G5 HE", 50, 40000),
            new MouseModel(0xD08A, "Keychron M6 HE 8K", 50, 30000),
            new MouseModel(0xD08C, "Keychron G10 HE", 50, 30000),
            new MouseModel(0xD091, "Keychron M8 HE", 50, 30000),
            new MouseModel(0xD092, "Keychron G9 HE 8K", 50, 30000),
            new MouseModel(0xD09D, "Keychron G6 HE 8K", 50, 40000),
            new MouseModel(0xD0A2, "Keychron G6 HE 8K", 50, 40000),
            new MouseModel(0xD0A3, "Keychron G3 HE", 50, 40000)
        };
    }
}
