// FlatOut 2 Controller – Menüs von FlatOut 2 mit dem Controller bedienen
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;

namespace FlatOut2Controller
{
    /// <summary>Alles, was sich auf einen Knopf legen lässt.</summary>
    internal enum Aktion { Bestaetigen, Zurueck, Loeschen, Pause, Gas, Bremse }

    /// <summary>Einstellungen in %APPDATA%\FlatOut 2 Controller\Einstellungen.ini (Ort und Aufbau seit 1.0 gleich).</summary>
    internal sealed class Einstellungen
    {
        public const int AnzahlAktionen = 6;
        public const int KeinKnopf = -1;
        private const string Kopf = "[FlatOut 2 Controller]";

        /// <summary>Gleiche Grenze beim Lesen und Schreiben.</summary>
        private const int MaxDatei = 64 * 1024;

        public string SpielPfad = "";
        /// <summary>Prüfwert der bestätigten Spieldatei (Spieldatei.Pruefwert), leer = noch nicht bestätigt.</summary>
        public string SpielPruefwert = "";
        public string Sprache = L.AutoSetting;
        /// <summary>Updates: Namen wie in den anderen Programmen, weil UpdateCheck.cs und AboutDialog.cs sie benutzen.</summary>
        public bool UpdateCheck = true, AutoInstall;
        /// <summary>Zeitpunkt der letzten Prüfung (UTC, ISO 8601).</summary>
        public string LastUpdateCheck = "";
        /// <summary>Version, nach der am Ende des Spiels schon einmal gefragt wurde.</summary>
        public string UpdateGefragt = "";
        /// <summary>Version, für die der Benutzer die Administratorrechte abgelehnt hat: nicht mehr von selbst installieren, nur von Hand.</summary>
        public string UpdateAbgelehnt = "";
        public bool StickAlsRichtung = true;
        public bool Fahrautomatik = true;
        /// <summary>Die Datei gab es schon (sonst öffnet sich beim Start die Einrichtung).</summary>
        public bool Vorhanden;

        public int[] Xbox = Standard(true);
        public int[] Andere = Standard(false);

        /// <summary>Wie Standard; bei Nintendo liegen A, B und X auf anderen Nummern: A (2), B (1), X (4), Plus (10), ZR (8), ZL (7).</summary>
        public static int[] StandardFuer(Bauart art)
        {
            return art == Bauart.Nintendo ? new[] { 1, 0, 3, 9, 7, 6 } : Standard(art == Bauart.Xbox);
        }

        /// <summary>
        /// Standardbelegung in der Reihenfolge von Aktion. Xbox: A, B, Y, Menü, RT, LT. Andere Controller, Reihenfolge wie
        /// bei PlayStation: Kreuz (2), Kreis (3), Dreieck (4), Options (10), R2 (8), L2 (7).
        /// </summary>
        public static int[] Standard(bool xbox)
        {
            return xbox ? new[] { 0, 1, 3, 7, 11, 10 } : new[] { 1, 2, 3, 9, 7, 6 };
        }

        public int[] Belegung(bool xbox) { return xbox ? Xbox : Andere; }

        public Einstellungen Kopie()
        {
            var e = new Einstellungen();
            e.Uebernehmen(this);
            return e;
        }

        public void Uebernehmen(Einstellungen e)
        {
            SpielPfad = e.SpielPfad; SpielPruefwert = e.SpielPruefwert; Sprache = e.Sprache;
            StickAlsRichtung = e.StickAlsRichtung; Fahrautomatik = e.Fahrautomatik;
            UpdateCheck = e.UpdateCheck; AutoInstall = e.AutoInstall;
            LastUpdateCheck = e.LastUpdateCheck; UpdateGefragt = e.UpdateGefragt; UpdateAbgelehnt = e.UpdateAbgelehnt;
            Vorhanden = e.Vorhanden;
            Xbox = (int[])e.Xbox.Clone(); Andere = (int[])e.Andere.Clone();
        }

        /// <summary>Eigener Datenordner (auch für Fehler.log).</summary>
        public static string Ordner
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "FlatOut 2 Controller"); }
        }

        public static string Datei { get { return Path.Combine(Ordner, "Einstellungen.ini"); } }

        // ------------------------------------------------------------------ Laden

        /// <summary>
        /// Grund, warum die vorhandene Datei nicht geladen wurde, sonst null. Solange er gesetzt ist, wird die Datei nicht
        /// geschrieben (Regel „Eigene Einstellungs- und Datendateien laden“).
        /// </summary>
        public static string LadeFehler { get; private set; }

        public static Einstellungen Laden() { return Laden(Datei); }

        public static Einstellungen Laden(string datei)
        {
            LadeFehler = null;
            var e = new Einstellungen();
            try
            {
                string text = Lesen(datei);
                if (text == null) LadeFehler = L.T("Die Datei ist zu groß.");
                else if (text.IndexOf(Kopf, StringComparison.OrdinalIgnoreCase) < 0) LadeFehler = L.T("Die Datei enthält keine Einstellungen von FlatOut 2 Controller.");
                else { e.AusText(text); e.Vorhanden = true; }
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            catch (Exception ex) { LadeFehler = ex.Message; }
            if (LadeFehler != null) Log.Write("Einstellungen laden", LadeFehler);
            if (e.SpielPfad.Length == 0) e.SpielPfad = SpielSuchen();
            return e;
        }

        /// <summary>Datei lesen; ist sie gerade gesperrt, bis zu 1 s lang wiederholen. null, wenn sie zu groß ist.</summary>
        private static string Lesen(string datei)
        {
            for (int i = 0; ; i++)
            {
                try { return SafeIo.ReadText(datei, MaxDatei); }
                catch (Exception ex)
                {
                    if (i >= 9 || ex is FileNotFoundException || ex is DirectoryNotFoundException ||
                        !(ex is IOException || ex is UnauthorizedAccessException)) throw;
                }
                Thread.Sleep(100);
            }
        }

        /// <summary>„Neu beginnen“: Die nicht lesbare Datei bleibt als Einstellungen-alt-&lt;Datum&gt;.ini erhalten.</summary>
        public static Einstellungen NeuBeginnen()
        {
            SafeFile.RenameFile(Datei, "Einstellungen-alt-" +
                DateTime.Now.ToString("yyyy-MM-dd-HHmmss", System.Globalization.CultureInfo.InvariantCulture) + ".ini");
            LadeFehler = null;
            return Laden();
        }

        internal void AusText(string text)
        {
            foreach (string zeile in text.Split('\n'))
            {
                int i = zeile.IndexOf('=');
                if (i > 0) Setzen(zeile.Substring(0, i).Trim(), zeile.Substring(i + 1).Trim());
            }
        }

        private void Setzen(string name, string wert)
        {
            if (name == "Spiel") { SpielPfad = wert; return; }
            if (name == "SpielPruefwert") { SpielPruefwert = wert; return; }
            if (name == "Sprache") { Sprache = L.ParseSetting(wert); return; }
            if (name == "AutomatischPruefen") { UpdateCheck = wert != "0"; return; }
            if (name == "AutomatischAktualisieren") { AutoInstall = wert == "1"; return; }
            if (name == "LetzteUpdatePruefung") { LastUpdateCheck = wert; return; }
            if (name == "UpdateGefragt") { UpdateGefragt = wert; return; }
            if (name == "UpdateAbgelehnt") { UpdateAbgelehnt = wert; return; }
            if (name == "StickAlsRichtung") { StickAlsRichtung = wert != "0"; return; }
            if (name == "Fahrautomatik") { Fahrautomatik = wert != "0"; return; }

            int punkt = name.IndexOf('.');
            int knopf;
            Aktion a;
            if (punkt < 0 || !int.TryParse(wert, out knopf) || knopf < KeinKnopf || knopf > 31) return;
            if (!Enum.TryParse(name.Substring(punkt + 1), out a) || !Enum.IsDefined(typeof(Aktion), a)) return;
            string art = name.Substring(0, punkt);
            if (art == "Xbox") Xbox[(int)a] = knopf;
            else if (art == "Andere") Andere[(int)a] = knopf;
        }

        // ------------------------------------------------------------------ Speichern

        internal string AlsText()
        {
            var z = new List<string>();
            z.Add(Kopf);
            z.Add("Spiel=" + SpielPfad);
            z.Add("SpielPruefwert=" + SpielPruefwert);
            z.Add("Sprache=" + Sprache);
            z.Add("AutomatischPruefen=" + (UpdateCheck ? "1" : "0"));
            z.Add("AutomatischAktualisieren=" + (AutoInstall ? "1" : "0"));
            z.Add("LetzteUpdatePruefung=" + LastUpdateCheck);
            z.Add("UpdateGefragt=" + UpdateGefragt);
            z.Add("UpdateAbgelehnt=" + UpdateAbgelehnt);
            z.Add("StickAlsRichtung=" + (StickAlsRichtung ? "1" : "0"));
            z.Add("Fahrautomatik=" + (Fahrautomatik ? "1" : "0"));
            foreach (Aktion a in Enum.GetValues(typeof(Aktion))) z.Add("Xbox." + a + "=" + Xbox[(int)a]);
            foreach (Aktion a in Enum.GetValues(typeof(Aktion))) z.Add("Andere." + a + "=" + Andere[(int)a]);
            return string.Join("\r\n", z.ToArray()) + "\r\n";
        }

        /// <summary>
        /// Nebenbei speichern (Zeitpunkt der Update-Prüfung). Vor der ersten Einrichtung nicht, sonst gälte sie als erledigt.
        /// </summary>
        public void Save() { if (Vorhanden && LadeFehler == null) Speichern(); }

        /// <summary>Speichern; Rückgabe: Grund, warum nicht gespeichert wurde, sonst null.</summary>
        public string Speichern()
        {
            if (LadeFehler != null) return L.T("Die Einstellungsdatei ist nicht lesbar und bleibt bis zum Neustart unverändert.");
            try
            {
                SafeFile.WriteText(Datei, AlsText(), new UTF8Encoding(false), true, true);
                Vorhanden = true;
                return null;
            }
            catch (Exception ex)
            {
                Log.Write("Einstellungen speichern", ex);
                return ex.Message;
            }
        }

        // ------------------------------------------------------------------ Spiel suchen

        /// <summary>
        /// Vorschlag für die Einrichtung: neben dem Programm, einen Ordner darüber und an üblichen Orten der lokalen Laufwerke.
        /// </summary>
        private static string SpielSuchen()
        {
            const string exe = "FlatOut2.exe";
            var orte = new List<string>();
            try
            {
                string hier = AppInfo.ExeDirectory;
                orte.Add(Path.Combine(hier, exe));
                orte.Add(Path.GetFullPath(Path.Combine(hier, "..", exe)));
                string[] ordner = { @"Spiele\FlatOut2", @"Spiele\FlatOut 2", @"Games\FlatOut2", @"Games\FlatOut 2", @"GOG Games\FlatOut 2",
                    @"Program Files (x86)\Steam\steamapps\common\FlatOut2", @"SteamLibrary\steamapps\common\FlatOut2",
                    @"Program Files (x86)\Empire Interactive\FlatOut2" };
                foreach (DriveInfo d in DriveInfo.GetDrives())
                    if (d.DriveType == DriveType.Fixed)
                        foreach (string o in ordner) orte.Add(Path.Combine(d.Name, o, exe));
            }
            catch (Exception ex) { Log.Write("Spiel suchen", ex); }
            foreach (string o in orte) if (Spieldatei.Vorhanden(o)) return o;
            return "";
        }
    }
}