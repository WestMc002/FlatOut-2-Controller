// FlatOut 2 Controller – Menüs von FlatOut 2 mit dem Controller bedienen
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using System.Windows.Forms;

namespace FlatOut2Controller
{
    internal static class Programm
    {
        [STAThread]
        private static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Theme.Accent = Theme.SystemAccent;

            // Bilder für GitHub mit Beispieldaten: "FlatOut 2 Controller.exe" --screenshots [Zielordner]
            int bild = Array.FindIndex(args, a => string.Equals(a, "--screenshots", StringComparison.OrdinalIgnoreCase));
            if (bild >= 0)
            {
                L.Set("de"); // immer deutsch
                return Demo.RunScreenshots(bild + 1 < args.Length ? args[bild + 1] : Path.Combine(AppInfo.ExeDirectory, "Screenshots")) ? 0 : 1;
            }

            L.Set(L.AutoSetting);
            // Hilfsaufruf für den Spielstart mit normalen Rechten, vor der Einzelinstanz-Sperre
            if (Array.IndexOf(args, Starthelfer.Argument) >= 0) return Starthelfer.Ausfuehren(args);
            bool tray = Hat(args, "/tray");
            bool nachUpdate = UpdateArgumente(args);
            bool neu;
            using (Mutex sperre = SingleInstance.Acquire(nachUpdate || InstallNow, DateTime.UtcNow.AddSeconds(30), out neu))
            {
                if (sperre == null || !neu)
                {
                    // läuft schon: dort die Einstellungen öffnen
                    try { using (EventWaitHandle e = EventWaitHandle.OpenExisting(Spielbetrieb.ZeigenEreignis)) e.Set(); }
                    catch (Exception ex) { Log.Write("Start", "Laufendes Programm nicht erreichbar: " + ex.Message); }
                    if (nachUpdate || InstallNow) Log.Write("Start", "Neustart abgebrochen – die bisherige Instanz läuft noch.");
                    return 0;
                }
                AppDomain.CurrentDomain.UnhandledException += delegate (object s, UnhandledExceptionEventArgs e)
                { Log.Write("Unerwarteter Fehler", e.ExceptionObject as Exception); };
                Application.ThreadException += delegate (object s, ThreadExceptionEventArgs e)
                {
                    Log.Write("Unerwarteter Fehler", e.Exception);
                    MessageBox.Show(L.F("Unerwarteter Fehler:\n\n{0}", e.Exception.Message), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
                };

                Einstellungen einstellungen = Laden();
                if (einstellungen == null) return 0; // „Beenden“
                bool einrichten = !einstellungen.Vorhanden || !Spieldatei.Vorhanden(einstellungen.SpielPfad)
                    || (Control.ModifierKeys & Keys.Control) != 0
                    || Hat(args, "/setup") || Hat(args, "/einrichten");
                Startart art = nachUpdate ? Startart.NachUpdate : InstallNow || OldInstanceUnclear ? Startart.Aktualisieren
                    : einrichten ? Startart.Einrichten : Startart.Spielen;
                Application.Run(new Spielbetrieb(einstellungen, art, tray));
            }
            return 0;
        }

        private static bool Hat(string[] args, string name)
        {
            return Array.Exists(args, a => string.Equals(a, name, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Versuchskennung aus „--nach-update“: nur das Ergebnis genau dieses Versuchs lesen.</summary>
        internal static string UpdateAttempt;
        /// <summary>„--aktualisieren“: lief mit Administratorrechten und hat sich für das Update mit normalen Rechten neu gestartet.</summary>
        internal static bool InstallNow;
        /// <summary>„--aktualisieren“, aber das Ende der alten Instanz ließ sich nicht bestätigen: nicht installieren.</summary>
        internal static bool OldInstanceUnclear;
        /// <summary>Version und SHA-256 des Release, dem die alte Instanz zugestimmt hat.</summary>
        internal static string ApprovedVersion, ApprovedSha256;

        /// <summary>
        /// Argumente des Selbst-Updates auswerten (Ablauf wie in WindowGrid). „--aktualisieren &lt;Prozess-ID&gt; &lt;Kennung&gt;“
        /// gilt nur, wenn die alte Instanz den Auftrag über ihren Kanal erteilt hat. Rückgabe: Neustart nach einem Update.
        /// </summary>
        private static bool UpdateArgumente(string[] args)
        {
            int i = Array.FindIndex(args, a => string.Equals(a, "--nach-update", StringComparison.OrdinalIgnoreCase));
            if (i >= 0)
            {
                if (i + 1 < args.Length && Updater.IsAttemptId(args[i + 1])) UpdateAttempt = args[i + 1];
                return true;
            }
            i = Array.FindIndex(args, a => string.Equals(a, "--aktualisieren", StringComparison.OrdinalIgnoreCase));
            if (i < 0) return false;
            int pid = 0;
            long start;
            if (i + 1 < args.Length)
                int.TryParse(args[i + 1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out pid);
            string abgelehnt = Updater.AcceptRestart(pid, i + 2 < args.Length ? args[i + 2] : null, out start, out ApprovedVersion, out ApprovedSha256);
            if (abgelehnt != null)
            {
                Log.Write("Update", "Start mit „--aktualisieren“ ohne Updateauftrag – nicht installiert (" + abgelehnt + ").");
                return false;
            }
            InstallNow = Updater.WaitForOldInstance(pid, start, 30000);
            OldInstanceUnclear = !InstallNow;
            if (OldInstanceUnclear) Log.Write("Update", "Update nicht installiert – das Ende der bisherigen Instanz ließ sich nicht bestätigen.");
            return false;
        }

        /// <summary>Einstellungen laden; ist die Datei vorhanden, aber nicht lesbar, nachfragen. null = beenden.</summary>
        private static Einstellungen Laden()
        {
            Einstellungen e = Einstellungen.Laden();
            L.Set(e.Sprache);
            if (Einstellungen.LadeFehler == null) return e;
            int wahl = MessageBox.Choose(L.F("Die Einstellungen können nicht geladen werden.\n{0}\n\n{1}\n\n„Ohne Speichern weiter“: Es gelten Standardwerte, die Datei bleibt unverändert.\n„Neu beginnen“: Es gelten Standardwerte, die alte Datei bleibt als Kopie im selben Ordner.",
                Einstellungen.LadeFehler, Einstellungen.Datei), MessageBoxIcon.Warning,
                new[] { L.T("Neu beginnen"), L.T("Ohne Speichern weiter"), L.T("Beenden") }, 1);
            if (wahl == 2) return null;
            if (wahl == 0)
            {
                try { return Einstellungen.NeuBeginnen(); }
                catch (Exception ex)
                {
                    Log.Write("Einstellungen laden", ex);
                    MessageBox.Show(L.F("Die alte Datei konnte nicht umbenannt werden: {0}", ex.Message), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Error);
                }
            }
            return e;
        }
    }

    /// <summary>Name, Version und Orte des Programms; die Versionsnummer steht in VersionInfo.cs (Erstellen.bat).</summary>
    public static partial class AppInfo
    {
        public const string Name = "FlatOut 2 Controller";
        public const string ManualGerman = "Anleitung.txt", ManualEnglish = "Manual.txt";

        public static string ExeDirectory { get { return Path.GetDirectoryName(Application.ExecutablePath); } }

        /// <summary>Anleitung in der eingestellten Sprache; fehlt sie, die andere.</summary>
        public static string ManualPath
        {
            get
            {
                string eigene = Path.Combine(ExeDirectory, L.German ? ManualGerman : ManualEnglish);
                string andere = Path.Combine(ExeDirectory, L.German ? ManualEnglish : ManualGerman);
                return !File.Exists(eigene) && File.Exists(andere) ? andere : eigene;
            }
        }

        /// <summary>Angezeigt wird nur Haupt.Neben (z. B. 1.2), die volle Nummer steht im Tooltip des Info-Fensters.</summary>
        public static string ShownVersion { get { return ShortVersion(Version); } }

        public static string DisplayVersion { get { return ShownVersion; } }

        public static string ShortVersion(string version)
        {
            string[] t = (version ?? "").Split('.');
            return t.Length > 2 ? t[0] + "." + t[1] : version ?? "";
        }

        public static bool IsElevated
        {
            get
            {
                try
                {
                    using (WindowsIdentity id = WindowsIdentity.GetCurrent())
                        return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
                }
                catch (Exception) { return true; }
            }
        }

        public static Icon LoadIcon(int size)
        {
            try
            {
                using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream(Name + ".ico"))
                    if (s != null) return new Icon(s, size, size);
            }
            catch (Exception ex) { Log.Write("Symbol laden", ex); }
            return SystemIcons.Application;
        }
    }

    /// <summary>Dateien, Ordner und Adressen öffnen – auch als Administrator nur mit normalen Rechten.</summary>
    internal static class Oeffnen
    {
        public static void Ziel(string ziel, bool ordner)
        {
            if (Demo.Active) return;
            if (ordner && !ziel.EndsWith("\\", StringComparison.Ordinal)) ziel += "\\";
            if (AppInfo.IsElevated) { ShellOpen.AsNormalUser(ziel, "", ziel); return; }
            try
            {
                var p = new ProcessStartInfo(ziel);
                p.UseShellExecute = true;
                using (Process.Start(p)) { }
            }
            catch (Exception ex)
            {
                Log.Write("Öffnen", ziel + ": " + ex.Message);
                MessageBox.Show(L.F("Konnte nicht geöffnet werden:\n{0}\n\nGrund: {1}", ziel, ex.Message), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }

    internal static class NativeMethods
    {
        [DllImport("dwmapi.dll")]
        private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int value, int size);

        public static void UseDarkTitleBar(IntPtr hwnd, bool dark)
        {
            try
            {
                int value = dark ? 1 : 0;
                if (DwmSetWindowAttribute(hwnd, 20, ref value, 4) != 0) DwmSetWindowAttribute(hwnd, 19, ref value, 4);
            }
            catch (DllNotFoundException) { }
            catch (EntryPointNotFoundException) { }
        }
    }
}