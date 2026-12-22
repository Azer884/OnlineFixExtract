// "Extract Online-Fix file": extracts game archives into one games folder and adds shortcuts.
// Built with the .NET Framework csc.exe, so the language level is C# 5.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Win32;

namespace OnlineFixExtract
{
    public class Settings
    {
        public string GamesFolder { get; set; }
        public bool DesktopShortcut { get; set; }
        public bool StartMenuShortcut { get; set; }

        static string FilePath
        {
            get
            {
                return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "OnlineFixExtract", "settings.json");
            }
        }

        public static Settings Load()
        {
            try
            {
                var s = new JavaScriptSerializer().Deserialize<Settings>(File.ReadAllText(FilePath));
                return s != null && !string.IsNullOrEmpty(s.GamesFolder) ? s : null;
            }
            catch (Exception) { return null; }
        }

        public void Save()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
            File.WriteAllText(FilePath, new JavaScriptSerializer().Serialize(this));
        }
    }

    public static class Naming
    {
        static readonly Regex Part = new Regex(@"\.part(\d+)$", RegexOptions.IgnoreCase);
        static readonly Regex Tag = new Regex(@"-OFME$", RegexOptions.IgnoreCase);
        static readonly Regex Version = new Regex(@"([._ ]+(Build[._ ]*\d+|v\d+(\.\d+)*[a-z0-9]*))+$", RegexOptions.IgnoreCase);

        static string Stem(string archive)
        {
            return Part.Replace(Path.GetFileNameWithoutExtension(archive), "");
        }

        public static bool IsOnlineFix(string archive) { return Tag.IsMatch(Stem(archive)); }

        public static string FromFileName(string archive)
        {
            string s = Tag.Replace(Stem(archive), "");
            s = Version.Replace(s, "");
            s = Regex.Replace(s.Replace('.', ' ').Replace('_', ' '), @"\s+", " ");
            return Sanitize(s, Sanitize(Stem(archive), "Game"));
        }

        public static string Sanitize(string name, string fallback)
        {
            var bad = Path.GetInvalidFileNameChars();
            var s = new string((name ?? "").Where(c => !bad.Contains(c)).ToArray()).Trim().TrimEnd('.', ' ');
            if (s.Length == 0 || s == "." || s == "..") return fallback;
            if (Regex.IsMatch(s, @"^(CON|PRN|AUX|NUL|COM\d|LPT\d)$", RegexOptions.IgnoreCase)) s += " game";
            return s;
        }

        public static string Normalize(string s)
        {
            return new string(s.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        }

        // The archive's own top folder has the nicest spelling, but only when it is the same name.
        public static string Choose(string archive, string topFolder)
        {
            string fromFile = FromFileName(archive);
            if (topFolder != null && Normalize(topFolder) == Normalize(fromFile))
                return Sanitize(topFolder, fromFile);
            return fromFile;
        }

        public static string FirstVolume(string archive)
        {
            var m = Regex.Match(archive, @"\.part(\d+)\.rar$", RegexOptions.IgnoreCase);
            if (!m.Success || int.Parse(m.Groups[1].Value) == 1) return archive;
            string first = archive.Substring(0, m.Index) + ".part" + "1".PadLeft(m.Groups[1].Length, '0') + ".rar";
            return File.Exists(first) ? first : archive;
        }
    }

    public static class ExeFinder
    {
        static readonly Regex SkipDir = new Regex(@"^(_?CommonRedist|_?Redist|Redistributables?|DirectX|vcredist|DotNet|Engine)$", RegexOptions.IgnoreCase);
        static readonly Regex SkipExe = new Regex(@"(crashhandler|crashreport|crashpad|^unins|setup|install|redist|^dxsetup|^dotnetfx|^ndp\d|^oalinst|prereq|^notification_helper)", RegexOptions.IgnoreCase);

        public static bool IsCandidate(string relative)
        {
            var parts = relative.Split('\\');
            for (int i = 0; i < parts.Length - 1; i++)
                if (SkipDir.IsMatch(parts[i])) return false;
            return !SkipExe.IsMatch(Path.GetFileNameWithoutExtension(parts[parts.Length - 1]));
        }

        static int Score(string relative, string game, Func<string, bool> dirExists)
        {
            string name = Path.GetFileNameWithoutExtension(relative);
            string a = Naming.Normalize(name), b = Naming.Normalize(game);
            int score = 0;
            if (a.Length > 0 && a == b) score += 4;
            else if (a.Length > 2 && b.Length > 2 && (a.Contains(b) || b.Contains(a))) score += 2;
            // Unity games keep "<exe name>_Data" next to the game's exe.
            string dir = Path.GetDirectoryName(relative) ?? "";
            if (dirExists(Path.Combine(dir, name + "_Data"))) score += 8;
            return score;
        }

        // Returns the candidates, best first. "sure" is false when the person should pick.
        public static List<string> Rank(IEnumerable<string> exes, string game, Func<string, bool> dirExists, out bool sure)
        {
            var ranked = exes.Where(IsCandidate)
                .Select(x => new { Path = x, Depth = x.Count(c => c == '\\'), Score = Score(x, game, dirExists) })
                .OrderBy(x => x.Depth).ThenByDescending(x => x.Score).ThenBy(x => x.Path)
                .ToList();
            sure = ranked.Count == 1 ||
                (ranked.Count > 1 && (ranked[0].Depth < ranked[1].Depth || ranked[0].Score > ranked[1].Score));
            return ranked.Select(x => x.Path).ToList();
        }
    }

    public static class Archive
    {
        const string Password = "online-fix.me";

        public static string WinRarDir()
        {
            using (var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\WinRAR.exe"))
            {
                var exe = key == null ? null : key.GetValue(null) as string;
                if (exe != null && File.Exists(exe)) return Path.GetDirectoryName(exe);
            }
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "WinRAR");
            if (File.Exists(Path.Combine(dir, "WinRAR.exe"))) return dir;
            throw new ApplicationException("WinRAR was not found. Install WinRAR and try again.");
        }

        // File names inside the archive, or null when they cannot be read before extraction.
        public static List<string> List(string archive)
        {
            try
            {
                string ext = Path.GetExtension(archive).ToLowerInvariant();
                if (ext == ".zip")
                    using (var zip = ZipFile.OpenRead(archive))
                        return zip.Entries.Select(e => e.FullName.Replace('/', '\\')).Where(n => n.Length > 0).ToList();
                if (ext != ".rar") return null;
                string unrar = Path.Combine(WinRarDir(), "UnRAR.exe");
                if (!File.Exists(unrar)) return null;
                var psi = new ProcessStartInfo(unrar,
                    "lb -scfr " + (Naming.IsOnlineFix(archive) ? "-p" + Password : "-p-") + " -- \"" + archive + "\"");
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardInput = true;
                psi.StandardOutputEncoding = Encoding.UTF8;
                using (var p = Process.Start(psi))
                {
                    p.StandardInput.Close();
                    var lines = p.StandardOutput.ReadToEnd().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries).ToList();
                    p.WaitForExit();
                    return p.ExitCode == 0 && lines.Count > 0 ? lines : null;
                }
            }
            catch (Exception) { return null; }
        }

        public static string TopFolder(List<string> entries)
        {
            if (entries == null) return null;
            var tops = entries.Select(e => e.Split('\\')[0]).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            if (tops.Count != 1) return null;
            return entries.Any(e => e.Contains('\\')) ? tops[0] : null;
        }

        // Returns WinRAR's exit code: 0 is success, 1 is success with warnings.
        public static int Extract(string archive, string destination, bool silent)
        {
            var args = new StringBuilder("x -y ");
            if (silent) args.Append("-ibck -inul ");
            if (Naming.IsOnlineFix(archive)) args.Append("-p" + Password + " ");
            else if (silent) args.Append("-p- ");
            args.Append("-- \"").Append(archive).Append("\" \"").Append(destination).Append("\\\\\"");
            var psi = new ProcessStartInfo(Path.Combine(WinRarDir(), "WinRAR.exe"), args.ToString());
            psi.UseShellExecute = false;
            using (var p = Process.Start(psi))
            {
                p.WaitForExit();
                return p.ExitCode;
            }
        }
    }

    public class Options
    {
        public Settings Settings;
        public bool Auto;              // test mode: no windows, answers come from the command line
        public bool AutoUpdate;
        public string ShortcutFolder;  // test mode: where shortcuts are written
    }

    public static class Job
    {
        static bool ConfirmUpdate(Options o, string folder)
        {
            if (o.Auto) return o.AutoUpdate;
            return Ui.Ask("This folder already exists:\n\n" + folder +
                "\n\nUpdate it? Files with the same name are replaced. Other files, such as saves, are kept.\n\n" +
                "Close the game first. Choose No to cancel.");
        }

        public static string Run(string archive, Options o)
        {
            string games = Path.GetFullPath(o.Settings.GamesFolder);
            Directory.CreateDirectory(games);

            var entries = Archive.List(archive);
            string name = Naming.Choose(archive, Archive.TopFolder(entries));
            string target = Path.Combine(games, name);
            bool confirmed = false;
            if (Directory.Exists(target))
            {
                if (!ConfirmUpdate(o, target)) return name + ": cancelled, nothing changed.";
                confirmed = true;
            }

            string temp = Path.Combine(games, ".ofx-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(temp);
            bool keepTemp = false;
            int code;
            try
            {
                code = Archive.Extract(archive, temp, o.Auto);
                if (code != 0 && code != 1)
                    throw new ApplicationException(Explain(code));

                var dirs = Directory.GetDirectories(temp);
                string root = temp;
                if (dirs.Length == 1 && Directory.GetFiles(temp).Length == 0)
                {
                    root = dirs[0];
                    string better = Naming.Choose(archive, Path.GetFileName(root));
                    if (better != name)
                    {
                        name = better;
                        target = Path.Combine(games, name);
                        confirmed = false;
                    }
                }
                if (!Directory.EnumerateFileSystemEntries(root).Any())
                    throw new ApplicationException("The archive produced no files.");
                if (File.Exists(target))
                    throw new ApplicationException("A file is in the way: " + target);

                if (Directory.Exists(target))
                {
                    if (!confirmed && !ConfirmUpdate(o, target)) return name + ": cancelled, nothing changed.";
                    try { Merge(root, target); }
                    catch (Exception e)
                    {
                        keepTemp = true;
                        throw new ApplicationException("Update stopped part way: " + e.Message +
                            "\nClose the game, then extract again. Unmoved files are in " + temp);
                    }
                }
                else Directory.Move(root, target);
            }
            finally
            {
                if (!keepTemp) Remove(temp);
            }

            var report = new StringBuilder(name + ": extracted to " + target);
            if (code == 1)
                report.Append("\nWinRAR reported warnings. Some files may be missing; check your antivirus history.");
            AddShortcuts(name, target, o, report);
            return report.ToString();
        }

        static string Explain(int code)
        {
            switch (code)
            {
                case 3: return "The archive is damaged or the download is incomplete (checksum error).";
                case 5: return "Could not write the files. Check the games folder and your antivirus history.";
                case 9: return "Could not create a file. Check the games folder and your antivirus history.";
                case 10: return "No files were found in the archive.";
                case 11: return "Wrong password.";
                case 255: return "Extraction was cancelled.";
                default: return "WinRAR could not extract the archive (exit code " + code + "). The disk may be full or the download incomplete.";
            }
        }

        static void Merge(string from, string to)
        {
            Directory.CreateDirectory(to);
            foreach (var file in Directory.GetFiles(from))
            {
                string dest = Path.Combine(to, Path.GetFileName(file));
                if (File.Exists(dest))
                {
                    File.SetAttributes(dest, FileAttributes.Normal);
                    File.Delete(dest);
                }
                File.Move(file, dest);
            }
            foreach (var dir in Directory.GetDirectories(from))
                Merge(dir, Path.Combine(to, Path.GetFileName(dir)));
        }

        // Only ever called on the temporary folder this run created.
        static void Remove(string temp)
        {
            try
            {
                if (!Directory.Exists(temp)) return;
                foreach (var f in Directory.EnumerateFiles(temp, "*", SearchOption.AllDirectories))
                    File.SetAttributes(f, FileAttributes.Normal);
                Directory.Delete(temp, true);
            }
            catch (Exception) { }
        }

        static IEnumerable<string> FindExes(string root)
        {
            var pending = new Stack<string>();
            pending.Push(root);
            while (pending.Count > 0)
            {
                string dir = pending.Pop();
                string[] files, dirs;
                try
                {
                    files = Directory.GetFiles(dir, "*.exe");
                    dirs = Directory.GetDirectories(dir);
                }
                catch (Exception) { continue; }
                foreach (var f in files) yield return f.Substring(root.Length + 1);
                foreach (var d in dirs)
                    if ((File.GetAttributes(d) & FileAttributes.ReparsePoint) == 0) pending.Push(d);
            }
        }

        static void AddShortcuts(string name, string target, Options o, StringBuilder report)
        {
            var folders = new List<string>();
            if (o.Settings.DesktopShortcut)
                folders.Add(o.ShortcutFolder != null ? Path.Combine(o.ShortcutFolder, "Desktop")
                    : Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
            if (o.Settings.StartMenuShortcut)
                folders.Add(o.ShortcutFolder != null ? Path.Combine(o.ShortcutFolder, "StartMenu")
                    : Environment.GetFolderPath(Environment.SpecialFolder.Programs));
            if (folders.Count == 0) return;

            bool sure;
            var exes = ExeFinder.Rank(FindExes(target).ToList(), name, d => Directory.Exists(Path.Combine(target, d)), out sure);
            if (exes.Count == 0)
            {
                report.Append("\nNo game exe was found, so no shortcut was made.");
                return;
            }
            string exe = exes[0];
            if (!sure && !o.Auto)
            {
                exe = Ui.Pick(name, exes);
                if (exe == null)
                {
                    report.Append("\nNo shortcut was made.");
                    return;
                }
            }
            string full = Path.Combine(target, exe);
            try
            {
                foreach (var folder in folders)
                {
                    Directory.CreateDirectory(folder);
                    CreateShortcut(Path.Combine(folder, name + ".lnk"), full);
                }
                report.Append("\nShortcut created for " + exe);
            }
            catch (Exception e) { report.Append("\nThe shortcut could not be created: " + e.Message); }
        }

        static void CreateShortcut(string link, string exe)
        {
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic s = shell.CreateShortcut(link);
            s.TargetPath = exe;
            s.WorkingDirectory = Path.GetDirectoryName(exe);
            s.IconLocation = exe + ",0";
            s.Save();
        }
    }

    public static class Ui
    {
        const string Title = "Extract Online-Fix file";

        // A hidden topmost owner keeps message boxes from opening behind Explorer.
        static DialogResult Box(string text, MessageBoxButtons buttons, MessageBoxIcon icon)
        {
            using (var owner = new Form { TopMost = true })
                return MessageBox.Show(owner, text, Title, buttons, icon);
        }

        public static void Info(string text) { Box(text, MessageBoxButtons.OK, MessageBoxIcon.Information); }
        public static bool Ask(string text) { return Box(text, MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes; }

        static Form Window(string title, int width, int height)
        {
            return new Form
            {
                Text = title, ClientSize = new Size(width, height), TopMost = true,
                FormBorderStyle = FormBorderStyle.FixedDialog, MaximizeBox = false, MinimizeBox = false,
                StartPosition = FormStartPosition.CenterScreen, Font = new Font("Segoe UI", 9f),
                AutoScaleDimensions = new SizeF(96f, 96f), AutoScaleMode = AutoScaleMode.Dpi
            };
        }

        static void AddButtons(Form form, string okText)
        {
            var ok = new Button { Text = okText, DialogResult = DialogResult.OK, Size = new Size(90, 28) };
            var cancel = new Button { Text = "Cancel", DialogResult = DialogResult.Cancel, Size = new Size(90, 28) };
            ok.Location = new Point(form.ClientSize.Width - 200, form.ClientSize.Height - 40);
            cancel.Location = new Point(form.ClientSize.Width - 102, form.ClientSize.Height - 40);
            form.Controls.Add(ok);
            form.Controls.Add(cancel);
            form.AcceptButton = ok;
            form.CancelButton = cancel;
        }

        public static Settings Setup(Settings current)
        {
            using (var form = Window(Title + " - Settings", 480, 180))
            {
                string suggested = Directory.Exists(@"D:\Games") ? @"D:\Games"
                    : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Games");
                form.Controls.Add(new Label { Text = "Always extract games to:", AutoSize = true, Location = new Point(12, 12) });
                var box = new TextBox { Text = current == null ? suggested : current.GamesFolder, Location = new Point(12, 34), Width = 356 };
                var browse = new Button { Text = "Browse...", Location = new Point(378, 33), Size = new Size(90, 26) };
                browse.Click += delegate
                {
                    using (var dialog = new FolderBrowserDialog { SelectedPath = box.Text, Description = "Choose your games folder" })
                        if (dialog.ShowDialog(form) == DialogResult.OK) box.Text = dialog.SelectedPath;
                };
                var desktop = new CheckBox { Text = "Create a shortcut on the Desktop", AutoSize = true, Location = new Point(12, 70), Checked = current == null || current.DesktopShortcut };
                var start = new CheckBox { Text = "Create a shortcut in the Start menu", AutoSize = true, Location = new Point(12, 96), Checked = current != null && current.StartMenuShortcut };
                form.Controls.AddRange(new Control[] { box, browse, desktop, start });
                AddButtons(form, "Save");

                while (form.ShowDialog() == DialogResult.OK)
                {
                    try
                    {
                        string folder = box.Text.Trim();
                        if (!Path.IsPathRooted(folder) || folder.Length < 3) throw new ApplicationException("Enter a full folder path.");
                        Directory.CreateDirectory(folder);
                        var s = new Settings { GamesFolder = folder, DesktopShortcut = desktop.Checked, StartMenuShortcut = start.Checked };
                        s.Save();
                        return s;
                    }
                    catch (Exception e) { Info("That folder cannot be used: " + e.Message); }
                }
                return null;
            }
        }

        public static string Pick(string game, List<string> exes)
        {
            using (var form = Window("Which file starts " + game + "?", 440, 260))
            {
                var list = new ListBox { Location = new Point(12, 12), Size = new Size(416, 196), HorizontalScrollbar = true };
                list.Items.AddRange(exes.Cast<object>().ToArray());
                list.SelectedIndex = 0;
                list.DoubleClick += delegate { form.DialogResult = DialogResult.OK; };
                form.Controls.Add(list);
                AddButtons(form, "Choose");
                return form.ShowDialog() == DialogResult.OK ? (string)list.SelectedItem : null;
            }
        }
    }

    static class Program
    {
        [System.Runtime.InteropServices.DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        // --dry-run <archive>...                        print what would happen
        // --auto <games> <shortcuts> <update|cancel> <archive>...   test run without windows
        // --settings                                    open the settings window
        // <archive>...                                  normal use
        [STAThread]
        static int Main(string[] args)
        {
            SetProcessDPIAware();
            Application.EnableVisualStyles();
            try
            {
                if (args.Length > 0 && args[0] == "--dry-run") return DryRun(args.Skip(1));
                if (args.Length == 0 || args[0] == "--settings")
                {
                    Ui.Setup(Settings.Load());
                    return 0;
                }

                var o = new Options();
                IEnumerable<string> files = args;
                if (args[0] == "--auto")
                {
                    o.Auto = true;
                    o.ShortcutFolder = args[2];
                    o.AutoUpdate = args[3] == "update";
                    o.Settings = new Settings { GamesFolder = args[1], DesktopShortcut = true, StartMenuShortcut = true };
                    files = args.Skip(4);
                }
                else
                {
                    o.Settings = Settings.Load() ?? Ui.Setup(null);
                    if (o.Settings == null) return 0;
                }

                var reports = new List<string>();
                bool failed = false;
                foreach (var file in files.Select(Path.GetFullPath).Select(Naming.FirstVolume).Distinct(StringComparer.OrdinalIgnoreCase).ToList())
                {
                    try { reports.Add(Job.Run(file, o)); }
                    catch (Exception e)
                    {
                        failed = true;
                        reports.Add(Path.GetFileName(file) + ": FAILED. " + e.Message);
                    }
                }
                if (o.Auto) Console.WriteLine(string.Join("\n\n", reports));
                else Ui.Info(string.Join("\n\n", reports));
                return failed ? 1 : 0;
            }
            catch (Exception e)
            {
                if (args.Length > 0 && (args[0] == "--auto" || args[0] == "--dry-run")) Console.WriteLine(e.ToString());
                else Ui.Info(e.Message);
                return 2;
            }
        }

        static int DryRun(IEnumerable<string> files)
        {
            foreach (var file in files)
            {
                var entries = Archive.List(file);
                string top = Archive.TopFolder(entries);
                string name = Naming.Choose(file, top);
                Console.WriteLine(Path.GetFileName(file));
                Console.WriteLine("  name: " + name + "   password: " + (Naming.IsOnlineFix(file) ? "online-fix.me" : "none") +
                    "   entries: " + (entries == null ? "unreadable" : entries.Count.ToString()));
                if (entries == null) continue;
                var relative = entries.Select(e => top != null && e.StartsWith(top + "\\") ? e.Substring(top.Length + 1) : e).ToList();
                bool sure;
                var exes = ExeFinder.Rank(relative.Where(e => e.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)), name,
                    d => relative.Any(e => e.Equals(d, StringComparison.OrdinalIgnoreCase) || e.StartsWith(d + "\\", StringComparison.OrdinalIgnoreCase)), out sure);
                Console.WriteLine("  exe: " + (exes.Count == 0 ? "(none)" : exes[0] + (sure ? "" : "   (would ask; " + exes.Count + " choices)")));
            }
            return 0;
        }
    }
}
