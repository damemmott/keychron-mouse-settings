using System;
using System.Collections.Generic;
using System.IO;
using System.Web.Script.Serialization;

namespace KeychronDpi
{
    internal enum MacroStepType
    {
        KeyDown = 0,
        KeyUp = 1,
        Delay = 2,
        MouseDown = 3,
        MouseUp = 4
    }

    /// <summary>One event in a macro. Code is a virtual-key code, or a mouse
    /// button number (1 left, 2 right, 3 middle) for the mouse steps.</summary>
    internal sealed class MacroStep
    {
        public MacroStepType Type { get; set; }
        public int Code { get; set; }
        public int Delay { get; set; }

        public MacroStep()
        {
        }

        public MacroStep(MacroStepType type, int code, int delay)
        {
            Type = type;
            Code = code;
            Delay = delay;
        }
    }

    internal sealed class Macro
    {
        public string Name { get; set; }
        public List<MacroStep> Steps { get; set; }

        public Macro()
        {
            Name = "";
            Steps = new List<MacroStep>();
        }

        public Macro(string name)
        {
            Name = name;
            Steps = new List<MacroStep>();
        }
    }

    /// <summary>Button number (3 middle, 4 back, 5 forward) -> macro index.</summary>
    internal sealed class Assignment
    {
        public int Button { get; set; }
        public int Macro { get; set; }
    }

    internal sealed class Profile
    {
        public string Name { get; set; }
        public int[] Presets { get; set; }
        public List<Macro> Macros { get; set; }
        public List<Assignment> Assignments { get; set; }

        public Profile()
        {
            Name = "Profile";
            Presets = new int[] { 400, 800, 1600, 3200, 6400 };
            Macros = new List<Macro>();
            Assignments = new List<Assignment>();
        }

        /// <summary>Macro index bound to a button, or -1.</summary>
        public int AssignmentFor(int button)
        {
            for (int i = 0; i < Assignments.Count; i++)
            {
                if (Assignments[i].Button == button)
                    return Assignments[i].Macro;
            }
            return -1;
        }

        /// <summary>Which button a macro is bound to, or -1.</summary>
        public int ButtonFor(int macroIndex)
        {
            for (int i = 0; i < Assignments.Count; i++)
            {
                if (Assignments[i].Macro == macroIndex)
                    return Assignments[i].Button;
            }
            return -1;
        }

        public void Assign(int button, int macroIndex)
        {
            // One button plays one macro, so drop any stale binding for either side.
            for (int i = Assignments.Count - 1; i >= 0; i--)
            {
                if (Assignments[i].Button == button || Assignments[i].Macro == macroIndex)
                    Assignments.RemoveAt(i);
            }
            Assignment a = new Assignment();
            a.Button = button;
            a.Macro = macroIndex;
            Assignments.Add(a);
        }

        /// <summary>Removes a macro and repairs every index that pointed past it.</summary>
        public void RemoveMacro(int index)
        {
            if (index < 0 || index >= Macros.Count)
                return;
            Macros.RemoveAt(index);
            for (int i = Assignments.Count - 1; i >= 0; i--)
            {
                int bound = Assignments[i].Macro;
                if (bound == index)
                    Assignments.RemoveAt(i);
                else if (bound > index)
                    Assignments[i].Macro = bound - 1;
            }
        }
    }

    internal sealed class ProfileFile
    {
        public int Active { get; set; }
        public List<Profile> Profiles { get; set; }

        public ProfileFile()
        {
            Active = 0;
            Profiles = new List<Profile>();
        }
    }

    /// <summary>
    /// Macro profiles, stored as JSON in %APPDATA%\KeychronDpi\profiles.json.
    /// The DPI presets of the *active* profile are mirrored into the registry
    /// (HKCU\Software\KeychronDpi\PresetN) so older builds, the tray menu and
    /// the test suite keep seeing them where they always have.
    /// </summary>
    internal sealed class Profiles
    {
        private readonly ProfileFile _file;
        private readonly string _path;

        public Profiles()
            : this(Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "KeychronDpi", "profiles.json"))
        {
        }

        public Profiles(string path)
        {
            _path = path;
            _file = Load(path);
            if (_file.Profiles.Count == 0)
                MigrateFromRegistry();
            AdoptRegistryPresets();
        }

        /// <summary>
        /// The registry holds the live copy of the active profile's presets
        /// (older builds and the test suite write it directly), so whatever is
        /// in there wins at startup. A profile is only touched when at least
        /// one preset is actually stored.
        /// </summary>
        private void AdoptRegistryPresets()
        {
            int[] presets;
            if (!Config.TryLoadPresets(out presets))
                return;

            Profile active = Active;
            bool changed = false;
            for (int i = 0; i < 5 && i < presets.Length; i++)
            {
                if (active.Presets[i] != presets[i])
                {
                    active.Presets[i] = presets[i];
                    changed = true;
                }
            }
            if (changed)
                Save();
        }

        public ProfileFile File { get { return _file; } }

        public int Count { get { return _file.Profiles.Count; } }

        public Profile Active
        {
            get
            {
                if (_file.Active < 0 || _file.Active >= _file.Profiles.Count)
                    _file.Active = 0;
                return _file.Profiles[_file.Active];
            }
        }

        public string[] Names()
        {
            string[] names = new string[_file.Profiles.Count];
            for (int i = 0; i < names.Length; i++)
                names[i] = _file.Profiles[i].Name;
            return names;
        }

        private static ProfileFile Load(string path)
        {
            try
            {
                if (!System.IO.File.Exists(path))
                    return new ProfileFile();
                string json = System.IO.File.ReadAllText(path);
                if (string.IsNullOrEmpty(json))
                    return new ProfileFile();
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                serializer.MaxJsonLength = 4 * 1024 * 1024;
                ProfileFile file = serializer.Deserialize<ProfileFile>(json);
                if (file == null || file.Profiles == null)
                    return new ProfileFile();
                for (int i = 0; i < file.Profiles.Count; i++)
                {
                    Profile p = file.Profiles[i];
                    if (p.Presets == null || p.Presets.Length != 5)
                        p.Presets = new int[] { 400, 800, 1600, 3200, 6400 };
                    if (p.Macros == null)
                        p.Macros = new List<Macro>();
                    if (p.Assignments == null)
                        p.Assignments = new List<Assignment>();
                    if (string.IsNullOrEmpty(p.Name))
                        p.Name = "Profile " + (i + 1);
                }
                if (file.Profiles.Count == 0)
                    file.Profiles.Add(new Profile());
                return file;
            }
            catch (Exception)
            {
                // A corrupt file must not stop the app from starting; keep the
                // broken copy around so nothing is silently lost.
                try { System.IO.File.Copy(path, path + ".bad", true); }
                catch (Exception) { }
                return new ProfileFile();
            }
        }

        /// <summary>First run: build the default profile from the presets an
        /// older version of this app left in the registry.</summary>
        private void MigrateFromRegistry()
        {
            Profile profile = new Profile();
            profile.Name = "Default";
            int[] presets = Config.LoadPresets();
            Array.Copy(presets, profile.Presets, 5);
            _file.Profiles.Add(profile);
            _file.Active = 0;
            Save();
        }

        public void Save()
        {
            try
            {
                string dir = Path.GetDirectoryName(_path);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                    Directory.CreateDirectory(dir);
                JavaScriptSerializer serializer = new JavaScriptSerializer();
                serializer.MaxJsonLength = 4 * 1024 * 1024;
                System.IO.File.WriteAllText(_path, serializer.Serialize(_file));
            }
            catch (Exception)
            {
            }
        }

        public void SwitchTo(int index)
        {
            if (index < 0 || index >= _file.Profiles.Count)
                return;
            _file.Active = index;
            Save();
        }

        public Profile AddProfile(string name)
        {
            Profile profile = new Profile();
            profile.Name = string.IsNullOrEmpty(name) ? "Profile " + (_file.Profiles.Count + 1) : name;
            // A new profile starts from the active one's presets, so switching
            // to it does not silently reset the mouse.
            Array.Copy(Active.Presets, profile.Presets, 5);
            _file.Profiles.Add(profile);
            Save();
            return profile;
        }

        public void RenameProfile(int index, string name)
        {
            if (index < 0 || index >= _file.Profiles.Count)
                return;
            if (string.IsNullOrEmpty(name))
                return;
            _file.Profiles[index].Name = name;
            Save();
        }

        public bool DeleteProfile(int index)
        {
            // Never leave the app with nothing to show.
            if (index < 0 || index >= _file.Profiles.Count || _file.Profiles.Count <= 1)
                return false;
            _file.Profiles.RemoveAt(index);
            if (_file.Active >= _file.Profiles.Count)
                _file.Active = _file.Profiles.Count - 1;
            Save();
            return true;
        }
    }
}
