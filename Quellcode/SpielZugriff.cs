// FlatOut 2 Controller – Menüs von FlatOut 2 mit dem Controller bedienen
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace FlatOut2Controller
{
    /// <summary>
    /// Spieldatei Ordner für Ordner öffnen. Prüfen und Öffnen sind ein Vorgang: Jeder Teil des Pfads wird geöffnet, ohne einer
    /// Umleitung zu folgen, am offenen Handle geprüft und bis Dispose festgehalten. Ein festgehaltener Ordner lässt sich weder
    /// umbenennen noch löschen und, weil er nicht leer ist, auch nicht in eine Umleitung verwandeln. Umleitungen löst diese
    /// Klasse selbst auf und geht dann den echten Pfad von vorn; danach enthält EchterPfad keine Umleitung mehr außer
    /// eingebundenen lokalen Volumes.
    /// Erlaubt sind nur lokale Laufwerke. Netzwerkpfade, zugeordnete Laufwerke und Umleitungen ins Netz werden abgelehnt, bevor
    /// Windows die Gegenstelle anspricht: Schon das Nachsehen, ob es die Datei gibt, kann dort eine Anmeldung auslösen.
    /// Grenze: Wer unter demselben Konto läuft, kann Laufwerksbuchstaben und eingebundene Volumes im selben Augenblick
    /// umhängen; ins Netz führt ein eingebundenes Volume nie.
    /// </summary>
    internal sealed class SpielZugriff : IDisposable
    {
        public enum Art
        {
            /// <summary>Nur prüfen, ob es die Datei gibt.</summary>
            Nachsehen,
            /// <summary>Lesen; andere dürfen die Datei solange nur lesen.</summary>
            Sperren
        }

        private const uint AttributeLesen = 0x80, Durchgehen = 0x20 /* FILE_TRAVERSE */, Lesen = 0x80000000;
        private readonly List<SafeFileHandle> gehalten = new List<SafeFileHandle>();
        private string laufwerkZiel; // \\Device\… des Laufwerksbuchstabens

        /// <summary>Warum der Pfad nicht benutzt wird, sonst null. Eine fehlende Datei ist kein Problem, nur nicht Gefunden.</summary>
        public string Problem { get; private set; }
        public bool Gefunden { get; private set; }
        /// <summary>Pfad ohne Umleitungen, zum Starten.</summary>
        public string EchterPfad { get; private set; }
        /// <summary>Interner Windows-Pfad (\\Device\…), eindeutig auch bei eingebundenen Volumes; null, wenn nicht lesbar.</summary>
        public string SystemPfad { get; private set; }
        /// <summary>Nur bei Sperren.</summary>
        public FileStream Inhalt { get; private set; }

        private SpielZugriff() { }

        /// <summary>Wirft keine Ausnahme; immer mit using bzw. Dispose verwenden.</summary>
        public static SpielZugriff Oeffnen(string pfad, Art art)
        {
            var z = new SpielZugriff();
            try { z.Gehen(pfad, art); }
            catch (Exception ex) { Log.Write("Spieldatei", ex); z.Problem = Unklar; }
            if (z.Problem != null) { z.Gefunden = false; z.Dispose(); }
            return z;
        }

        public void Dispose()
        {
            if (Inhalt != null) Inhalt.Dispose();
            for (int i = gehalten.Count - 1; i >= 0; i--) gehalten[i].Dispose();
            gehalten.Clear();
        }

        private static string Netz { get { return L.T("Bitte ein lokales Laufwerk wählen, kein Netzlaufwerk."); } }
        private static string Unklar { get { return L.T("Pfad nicht prüfbar. Bitte ein lokales Laufwerk wählen."); } }

        private void Gehen(string pfad, Art art)
        {
            for (int runde = 0; runde < 16; runde++) // jede Umleitung beginnt eine neue Runde
            {
                string[] teile;
                Problem = Spieldatei.NurText(pfad, out teile);
                if (Problem != null) return;
                string weiter;
                switch (LaufwerkZiel(teile[0], out weiter, out laufwerkZiel))
                {
                    case Ziel.Gesperrt: Problem = Netz; return;
                    case Ziel.Fehlt: return;
                    case Ziel.Umleitung: pfad = Anhaengen(weiter, teile, 1); continue; // subst
                }
                pfad = Teile(teile, art);
                if (pfad == null) return;
            }
            Problem = Unklar;
        }

        /// <summary>Einen Pfad ohne bekannte Umleitung abgehen. Rückgabe: neuer Pfad, wenn doch eine kam, sonst null.</summary>
        private string Teile(string[] teile, Art art)
        {
            string cur = teile[0].ToUpperInvariant() + "\\";
            for (int i = 1; i < teile.Length; i++)
            {
                string eltern = cur;
                cur = Path.Combine(cur, teile[i]);
                bool datei = i == teile.Length - 1, sperren = datei && art == Art.Sperren;
                uint zugriff = sperren ? Lesen : datei ? AttributeLesen : Durchgehen | AttributeLesen;
                // ohne FILE_SHARE_DELETE (4) lässt sich ein Ordner nicht umbenennen, die Datei zusätzlich nicht beschreiben
                uint freigabe = sperren ? 1u : datei ? 7u : 3u;
                SafeFileHandle h = Holen(cur, zugriff, freigabe, 0x02200000 /* BACKUP_SEMANTICS | OPEN_REPARSE_POINT */);
                if (h == null) return null;
                uint a;
                if (!Attribute(h, out a)) { Problem = Unklar; return null; }
                if ((a & 0x400 /* REPARSE_POINT */) != 0)
                {
                    var b = new byte[16384];
                    uint n;
                    string ziel;
                    if (!DeviceIoControl(h, 0x000900A8 /* FSCTL_GET_REPARSE_POINT */, IntPtr.Zero, 0, b, (uint)b.Length, out n, IntPtr.Zero)) { Problem = Unklar; return null; }
                    if (!Spieldatei.ZielLesen(b, (int)n, eltern, out ziel)) { Problem = Netz; return null; }
                    if (ziel != null) return Anhaengen(ziel, teile, i + 1);
                    // Keine Umleitung, aber der Inhalt kommt von einem Zusatzdienst (z. B. OneDrive). Ihn zu lesen hieße, die Datei
                    // ein zweites Mal zu öffnen; dazwischen ließe sie sich austauschen. Als Spieldatei deshalb nicht erlaubt.
                    if (datei) { Problem = L.T("Bitte das Spiel in einen normalen lokalen Ordner kopieren."); return null; }
                }
                if (datei == ((a & 0x10 /* DIRECTORY */) != 0)) return null; // Ordner statt Datei oder umgekehrt
                if (!datei) continue;
                EchterPfad = cur;
                var t = new StringBuilder(32768);
                uint l = GetFinalPathNameByHandle(h, t, (uint)t.Capacity, 2 /* VOLUME_NAME_NT */);
                SystemPfad = l > 0 && l < t.Capacity ? t.ToString() : null;
                // lange Namen statt 8.3, damit der Prozess später genauso heißt (bei eingebundenen Volumes passt der Anfang nicht)
                if (SystemPfad != null && laufwerkZiel != null && SystemPfad.StartsWith(laufwerkZiel + "\\", StringComparison.OrdinalIgnoreCase))
                    EchterPfad = cur.Substring(0, 2) + SystemPfad.Substring(laufwerkZiel.Length);
                if (sperren) Inhalt = new FileStream(h, FileAccess.Read);
                Gefunden = true;
            }
            return null;
        }

        private static string Anhaengen(string ziel, string[] teile, int ab)
        {
            for (; ab < teile.Length; ab++) ziel = ziel.TrimEnd('\\') + "\\" + teile[ab];
            return ziel;
        }

        /// <summary>Öffnen und festhalten. null: fehlt oder Problem gesetzt. Kurz belegte Ordner bis zu 0,5 s lang erneut versuchen.</summary>
        private SafeFileHandle Holen(string pfad, uint zugriff, uint freigabe, uint flags)
        {
            for (int versuch = 0; ; versuch++)
            {
                SafeFileHandle h = CreateFile(pfad, zugriff, freigabe, IntPtr.Zero, 3 /* OPEN_EXISTING */, flags, IntPtr.Zero);
                if (!h.IsInvalid) { gehalten.Add(h); return h; }
                int fehler = Marshal.GetLastWin32Error();
                h.Dispose();
                if (fehler == 32 /* SHARING_VIOLATION */ && versuch < 9) { Thread.Sleep(50); continue; }
                if (fehler == 2 || fehler == 3 || fehler == 21 /* kein Datenträger */) return null;
                Log.Write("Spieldatei", "Nicht zu öffnen (Windows-Fehler " + fehler + "): " + pfad);
                Problem = fehler == 32 ? L.T("Die Spieldatei ist gerade in Benutzung. Bitte noch einmal versuchen.") : Unklar;
                return null;
            }
        }

        private enum Ziel { Lokal, Umleitung, Fehlt, Gesperrt }

        /// <summary>Wohin führt der Laufwerksbuchstabe? Bei subst liefert weiter den Ordner dahinter.</summary>
        private static Ziel LaufwerkZiel(string laufwerk, out string weiter, out string ziel)
        {
            weiter = ziel = null;
            var t = new StringBuilder(4096);
            if (QueryDosDevice(laufwerk, t, (uint)t.Capacity) == 0) return Marshal.GetLastWin32Error() == 2 ? Ziel.Fehlt : Ziel.Gesperrt;
            ziel = t.ToString();
            if (ziel.StartsWith(@"\??\", StringComparison.Ordinal))
            {
                weiter = ziel.Substring(4);
                return weiter.Length >= 2 && weiter[1] == ':' ? Ziel.Umleitung : Ziel.Gesperrt; // sonst z. B. UNC\Server\…
            }
            foreach (string netz in new[] { @"\Device\Mup", @"\Device\LanmanRedirector", @"\Device\WebDavRedirector", @"\Device\WinDfs", @"\Device\RdpDr" })
                if (ziel.StartsWith(netz, StringComparison.OrdinalIgnoreCase)) return Ziel.Gesperrt;
            if (!ziel.StartsWith(@"\Device\", StringComparison.OrdinalIgnoreCase)) return Ziel.Gesperrt;
            uint typ = GetDriveType(laufwerk + "\\"); // erst jetzt, das Laufwerk ist kein bekanntes Netzlaufwerk
            return typ == 4 /* DRIVE_REMOTE */ || typ == 0 ? Ziel.Gesperrt : typ == 1 /* kein Datenträger */ ? Ziel.Fehlt : Ziel.Lokal;
        }

        private static bool Attribute(SafeFileHandle h, out uint a)
        {
            var b = new byte[52]; // BY_HANDLE_FILE_INFORMATION, die Attribute stehen am Anfang
            bool ok = GetFileInformationByHandle(h, b);
            a = BitConverter.ToUInt32(b, 0);
            return ok;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetDriveTypeW")]
        private static extern uint GetDriveType(string wurzel);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "QueryDosDeviceW")]
        private static extern uint QueryDosDevice(string laufwerk, StringBuilder ziel, uint groesse);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "CreateFileW")]
        private static extern SafeFileHandle CreateFile(string pfad, uint zugriff, uint freigabe, IntPtr schutz, uint art, uint flags, IntPtr vorlage);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetFileInformationByHandle(SafeFileHandle h, [Out] byte[] daten);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(SafeFileHandle h, uint code, IntPtr ein, uint einGroesse, [Out] byte[] aus, uint ausGroesse, out uint gelesen, IntPtr ueberlappt);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true, EntryPoint = "GetFinalPathNameByHandleW")]
        private static extern uint GetFinalPathNameByHandle(SafeFileHandle datei, StringBuilder pfad, uint groesse, uint art);
    }
}