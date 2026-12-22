// Self-contained installer and uninstaller. Built with csc.exe (C# 5).
//   OnlineFixExtract-Setup.exe [/quiet]
//   uninstall.exe /uninstall [/quiet]
using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("OnlineFixExtract Setup")]
[assembly: AssemblyProduct("OnlineFixExtract")]
[assembly: AssemblyVersion("1.1.1.0")]

namespace OnlineFixExtract
{
    static class Setup
    {
        const string Title = "OnlineFixExtract Setup";
        const string UninstallKey = @"Software\Microsoft\Windows\CurrentVersion\Uninstall\OnlineFixExtract";
        const string RemoveCerts =
            "Get-ChildItem Cert:\\LocalMachine\\TrustedPeople | Where-Object Subject -eq 'CN=OnlineFixExtract' | Remove-Item";
        static readonly string[] Files =
        {
            "OnlineFixExtract.exe", "OnlineFixExtract.exe.config", "OnlineFixMenu.dll", "logo.png",
            "OnlineFixExtract.msix", "OnlineFixExtract.cer"
        };

        static string Folder(Environment.SpecialFolder f) { return Environment.GetFolderPath(f); }
        static string AppDir { get { return Path.Combine(Folder(Environment.SpecialFolder.LocalApplicationData), "Programs", "OnlineFixExtract"); } }
        static string DataDir { get { return Path.Combine(Folder(Environment.SpecialFolder.LocalApplicationData), "OnlineFixExtract"); } }
        static string MenuLink { get { return Path.Combine(Folder(Environment.SpecialFolder.Programs), "Online-Fix Extract Settings.lnk"); } }

        static string Quote(string s) { return "'" + s.Replace("'", "''") + "'"; }

        static void PowerShell(string script, bool elevated, string failure)
        {
            script = "$ProgressPreference='SilentlyContinue'; $ErrorActionPreference='Stop'; try { " + script + " } catch { exit 1 }";
            var psi = new ProcessStartInfo(
                Path.Combine(Folder(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe"),
                "-NoProfile -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(script)));
            psi.WindowStyle = ProcessWindowStyle.Hidden;
            if (elevated) psi.Verb = "runas";
            else
            {
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                // A PowerShell 7 module path inherited from the caller breaks Windows PowerShell.
                psi.EnvironmentVariables.Remove("PSModulePath");
            }
            try
            {
                using (var p = Process.Start(psi))
                {
                    p.WaitForExit();
                    if (p.ExitCode != 0) throw new ApplicationException(failure);
                }
            }
            catch (System.ComponentModel.Win32Exception) { throw new ApplicationException(failure); }
        }

        static void Write(string name)
        {
            string path = Path.Combine(AppDir, name);
            // A loaded DLL or a running exe cannot be overwritten, but it can be renamed.
            if (File.Exists(path))
            {
                try { File.Delete(path); }
                catch (Exception) { File.Move(path, path + "." + Guid.NewGuid().ToString("N") + ".old"); }
            }
            using (var from = Assembly.GetExecutingAssembly().GetManifestResourceStream(name))
            using (var to = File.Create(path))
                from.CopyTo(to);
        }

        static void Install()
        {
            Directory.CreateDirectory(AppDir);
            PowerShell("Get-AppxPackage -Name OnlineFixExtract | Remove-AppxPackage", false, "The old version could not be removed.");
            foreach (var name in Files) Write(name);
            foreach (var old in Directory.GetFiles(AppDir, "*.old"))
                try { File.Delete(old); }
                catch (Exception) { }

            string cer = Path.Combine(AppDir, "OnlineFixExtract.cer");
            PowerShell(RemoveCerts + "; Import-Certificate -FilePath " + Quote(cer) + " -CertStoreLocation Cert:\\LocalMachine\\TrustedPeople",
                true, "The certificate was not trusted. Run Setup again and choose Yes on the admin prompt.");
            PowerShell("Add-AppxPackage -Path " + Quote(Path.Combine(AppDir, "OnlineFixExtract.msix")) +
                " -ExternalLocation " + Quote(AppDir), false, "Windows could not register the menu entry.");

            string app = Path.Combine(AppDir, "OnlineFixExtract.exe");
            dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell"));
            dynamic link = shell.CreateShortcut(MenuLink);
            link.TargetPath = app;
            link.Arguments = "--settings";
            link.WorkingDirectory = AppDir;
            link.Save();

            string uninstaller = Path.Combine(AppDir, "uninstall.exe");
            File.Copy(Application.ExecutablePath, uninstaller, true);
            using (var key = Registry.CurrentUser.CreateSubKey(UninstallKey))
            {
                key.SetValue("DisplayName", "Online-Fix Extract");
                key.SetValue("DisplayVersion", "1.1.1");
                key.SetValue("Publisher", "Azer884");
                key.SetValue("DisplayIcon", app);
                key.SetValue("InstallLocation", AppDir);
                key.SetValue("UninstallString", "\"" + uninstaller + "\" /uninstall");
                key.SetValue("QuietUninstallString", "\"" + uninstaller + "\" /uninstall /quiet");
                key.SetValue("NoModify", 1);
                key.SetValue("NoRepair", 1);
            }
        }

        static void Uninstall()
        {
            PowerShell("Get-AppxPackage -Name OnlineFixExtract | Remove-AppxPackage", false, "The menu entry could not be removed.");
            PowerShell(RemoveCerts, true, "The certificate was not removed. Run uninstall again and choose Yes on the admin prompt.");
            if (File.Exists(MenuLink)) File.Delete(MenuLink);
            if (Directory.Exists(DataDir)) Directory.Delete(DataDir, true);
            Registry.CurrentUser.DeleteSubKeyTree(UninstallKey, false);

            // uninstall.exe is running from the app folder, so delete the folder after it exits.
            var psi = new ProcessStartInfo("cmd.exe", "/c ping -n 4 127.0.0.1 >nul & rmdir /s /q \"" + AppDir + "\"");
            psi.UseShellExecute = false;
            psi.CreateNoWindow = true;
            psi.WorkingDirectory = Path.GetTempPath();
            Process.Start(psi);
        }

        [STAThread]
        static int Main(string[] args)
        {
            bool quiet = false, uninstall = false;
            foreach (var a in args)
            {
                if (a.Equals("/quiet", StringComparison.OrdinalIgnoreCase)) quiet = true;
                if (a.Equals("/uninstall", StringComparison.OrdinalIgnoreCase)) uninstall = true;
            }
            Application.EnableVisualStyles();
            try
            {
                if (!quiet)
                {
                    string question = uninstall
                        ? "Remove Online-Fix Extract?\n\nYour games and their shortcuts are kept."
                        : "Install Online-Fix Extract?\n\nIt adds \"Extract Online-Fix file\" to the right-click menu of .rar, .zip and .7z files.\n\n" +
                          "Windows will ask for admin permission once, to trust the app's self-signed certificate.\n\n" +
                          "For educational purposes only. WinRAR is required.";
                    if (MessageBox.Show(question, Title, MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
                        return 1;
                }
                if (uninstall) Uninstall();
                else Install();
                if (!quiet)
                    MessageBox.Show(uninstall ? "Online-Fix Extract was removed." : "Installed. Right-click an archive to use it.",
                        Title, MessageBoxButtons.OK, MessageBoxIcon.Information);
                return 0;
            }
            catch (Exception e)
            {
                if (quiet) Console.WriteLine(e.Message);
                else MessageBox.Show(e.Message, Title, MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 2;
            }
        }
    }
}
