// FlatOut 2 Controller – Menüs von FlatOut 2 mit dem Controller bedienen
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace FlatOut2Controller
{
    /// <summary>
    /// Welche Datei ist das Spiel? Der Prüfwert bindet die Bestätigung an Pfad und Inhalt. Grenze: Er steht in derselben INI
    /// wie der Pfad; ein Programm, das unter demselben Konto schreiben darf, kann beides passend ändern.
    /// </summary>
    internal static class Spieldatei
    {
        // ------------------------------------------------------------------ Pfad prüfen und öffnen

        /// <summary>Warum dieser Pfad nicht benutzt wird, sonst null (siehe SpielZugriff).</summary>
        public static string PfadProblem(string pfad) { using (SpielZugriff z = SpielZugriff.Oeffnen(pfad, SpielZugriff.Art.Nachsehen)) return z.Problem; }

        /// <summary>Pfad erlaubt und Datei vorhanden?</summary>
        public static bool Vorhanden(string pfad) { using (SpielZugriff z = SpielZugriff.Oeffnen(pfad, SpielZugriff.Art.Nachsehen)) return z.Gefunden; }

        /// <summary>Nur die Schreibweise prüfen, ganz ohne Zugriff auf Dateien oder Laufwerke.</summary>
        internal static string NurText(string pfad, out string[] teile)
        {
            teile = null;
            string p = (pfad ?? "").Replace('/', '\\');
            if (p.StartsWith("\\\\", StringComparison.Ordinal))
                return L.T("Bitte ein lokales Laufwerk wählen, kein Netzlaufwerk.");
            string voll = L.T("Bitte den vollständigen Pfad der FlatOut2.exe angeben.");
            if (p.Length < 4 || !(p[0] >= 'A' && p[0] <= 'Z' || p[0] >= 'a' && p[0] <= 'z') || p[1] != ':' || p[2] != '\\') return voll;
            if (p.IndexOf(':', 2) >= 0 || p.IndexOfAny(Path.GetInvalidPathChars()) >= 0 || p.IndexOfAny(new[] { '*', '?' }) >= 0) return voll;
            teile = p.Split(new[] { '\\' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string t in teile) if (t.TrimEnd(' ', '.').Length == 0) return voll; // auch „..“
            return null;
        }

        /// <summary>REPARSE_DATA_BUFFER auswerten (eigene Funktion, damit sie sich prüfen lässt).</summary>
        internal static bool ZielLesen(byte[] b, int n, string eltern, out string ziel)
        {
            ziel = null;
            if (n < 8) return false;
            uint art = BitConverter.ToUInt32(b, 0);
            if ((art & 0x20000000) == 0) return true;            // kein Stellvertreter: Die Datei liegt hier
            bool link = art == 0xA000000C;                       // Symlink, sonst Junction bzw. eingebundenes Volume
            if (!link && art != 0xA0000003) return false;
            int kopf = link ? 20 : 16;
            if (n < kopf) return false;
            int ab = kopf + BitConverter.ToUInt16(b, 8), lang = BitConverter.ToUInt16(b, 10);
            if (ab + lang > n) return false;
            string s = Encoding.Unicode.GetString(b, ab, lang);
            if (link && (BitConverter.ToUInt32(b, 16) & 1) != 0) // relativ zum Ordner der Verknüpfung
            {
                if (s.StartsWith("\\", StringComparison.Ordinal)) { ziel = eltern.Substring(0, 2) + s; return !s.StartsWith("\\\\", StringComparison.Ordinal); }
                var teile = new List<string>(eltern.TrimEnd('\\').Split('\\'));
                foreach (string t in s.Split('\\'))
                {
                    if (t.Length == 0 || t == ".") continue;
                    if (t != "..") teile.Add(t);
                    else if (teile.Count > 1) teile.RemoveAt(teile.Count - 1);
                }
                ziel = string.Join("\\", teile.ToArray()) + (teile.Count == 1 ? "\\" : "");
                return true;
            }
            if (!s.StartsWith(@"\??\", StringComparison.Ordinal)) return false;
            s = s.Substring(4);
            if (s.StartsWith("Volume{", StringComparison.OrdinalIgnoreCase)) return s.TrimEnd('\\').EndsWith("}", StringComparison.Ordinal);
            if (s.Length < 2 || s[1] != ':') return false;       // z. B. UNC\Server\Freigabe
            ziel = s;
            return true;
        }

        // ------------------------------------------------------------------ Datei

        /// <summary>
        /// Zum Prüfen und Starten öffnen: Bis Dispose lässt sich die Datei nicht ändern oder ersetzen und kein Ordner darüber
        /// umbenennen oder umleiten.
        /// </summary>
        public static SpielZugriff Oeffnen(string pfad)
        {
            SpielZugriff z = SpielZugriff.Oeffnen(pfad, SpielZugriff.Art.Sperren);
            if (z.Gefunden) return z;
            string problem = z.Problem;
            z.Dispose();
            if (problem != null) throw new IOException(problem);
            throw new FileNotFoundException(L.T("Die Spieldatei wurde nicht gefunden."));
        }

        public static string Pruefwert(string pfad)
        {
            using (SpielZugriff z = Oeffnen(pfad)) return Pruefwert(z.Inhalt, pfad);
        }

        /// <summary>SHA-256 über den Pfad (ohne Groß-/Kleinschreibung) und den Inhalt.</summary>
        public static string Pruefwert(Stream inhalt, string pfad)
        {
            using (SHA256 sha = SHA256.Create())
            {
                string datei = Hex(sha.ComputeHash(inhalt));
                return Hex(sha.ComputeHash(Encoding.UTF8.GetBytes(pfad.ToUpperInvariant() + "|" + datei)));
            }
        }

        private static string Hex(byte[] b) { return BitConverter.ToString(b).Replace("-", "").ToLowerInvariant(); }

        /// <summary>
        /// Interner Windows-Pfad (\\Device\…) der Datei, sonst null. Er ist eindeutig, auch wenn das Laufwerk als Ordner
        /// eingebunden ist.
        /// </summary>
        public static string SystemPfad(string pfad)
        {
            using (SpielZugriff z = SpielZugriff.Oeffnen(pfad, SpielZugriff.Art.Nachsehen)) return z.SystemPfad;
        }

        /// <summary>Alle Prozesse, die aus dieser Datei laufen; fremde = gleicher Name, aber nicht nachweislich diese Datei.</summary>
        public static int[] Prozesse(string systemPfad, out bool fremde)
        {
            fremde = false;
            if (systemPfad == null) return new int[0];
            // Der Name grenzt nur ein. Er kommt aus dem echten Pfad: Eine Verknüpfung in den Einstellungen kann anders heißen
            Process[] p = Process.GetProcessesByName(Path.GetFileNameWithoutExtension(systemPfad));
            int[] gleicherName = Array.ConvertAll(p, x => x.Id);
            foreach (Process x in p) x.Dispose();
            int[] ids = Array.FindAll(gleicherName, id => IstProzess(id, systemPfad));
            fremde = gleicherName.Length > 0 && ids.Length == 0;
            return ids;
        }

        /// <summary>
        /// Geprüfte und noch festgehaltene Spieldatei mit den eigenen Rechten starten (nur .exe); über die Shell nur, wenn das
        /// Spiel selbst Administratorrechte verlangt. Kehrt erst zurück, wenn der Prozess da ist oder feststeht, dass er nicht
        /// kommt. Rückgabe: Grund oder null.
        /// </summary>
        public static string Starten(string pfad)
        {
            try
            {
                if (!string.Equals(Path.GetExtension(pfad), ".exe", StringComparison.OrdinalIgnoreCase)) return L.T("Die Spieldatei muss eine .exe sein.");
                var p = new ProcessStartInfo(pfad);
                p.WorkingDirectory = Path.GetDirectoryName(pfad);
                p.UseShellExecute = false;
                try { using (Process.Start(p)) { } }
                catch (Win32Exception ex)
                {
                    if (ex.NativeErrorCode != 740) throw; // ERROR_ELEVATION_REQUIRED
                    p.UseShellExecute = true;
                    using (Process.Start(p)) { }
                }
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        /// <summary>Läuft das Spiel gerade, egal wer es gestartet hat? Darf aus jedem Thread aufgerufen werden.</summary>
        public static bool SpielLaeuft(string pfad)
        {
            bool fremde;
            return Prozesse(SystemPfad(pfad), out fremde).Length > 0;
        }

        /// <summary>Läuft dieser Prozess aus genau dieser Datei? Nicht lesbar gilt als nein.</summary>
        public static bool IstProzess(int id, string systemPfad)
        {
            if (systemPfad == null) return false;
            IntPtr p = OpenProcess(0x1000 /* PROCESS_QUERY_LIMITED_INFORMATION */, false, (uint)id);
            if (p == IntPtr.Zero) return false;
            try
            {
                var t = new StringBuilder(32768);
                uint n = (uint)t.Capacity;
                return QueryFullProcessImageName(p, 1 /* PROCESS_NAME_NATIVE */, t, ref n) &&
                    string.Equals(t.ToString(), systemPfad, StringComparison.OrdinalIgnoreCase);
            }
            finally { CloseHandle(p); }
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr OpenProcess(uint rechte, bool vererben, uint id);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "QueryFullProcessImageNameW")]
        private static extern bool QueryFullProcessImageName(IntPtr prozess, uint art, StringBuilder pfad, ref uint groesse);

        [DllImport("kernel32.dll")]
        private static extern bool CloseHandle(IntPtr handle);
    }
}