// FlatOut 2 Controller – Menüs von FlatOut 2 mit dem Controller bedienen
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using Microsoft.Win32.SafeHandles;

namespace FlatOut2Controller
{
    /// <summary>
    /// Spielstart, wenn FlatOut 2 Controller als Administrator läuft: Das Spiel soll nur normale Rechte bekommen. Der Explorer
    /// startet dafür nicht das Spiel, sondern dieses Programm noch einmal mit normalen Rechten („--spielstart“). Dieser
    /// Hilfsaufruf holt den Auftrag über einen Kanal ab, prüft und sperrt die Spieldatei selbst, startet sie direkt und meldet
    /// das Ergebnis. So hält immer der die Sperre, der startet, und das Ergebnis ist sicher statt geschätzt: Der Explorer
    /// selbst meldet weder Prozess noch Abbruch.
    /// Ablauf: Auftrag → BEREIT → LOS → OK oder FEHLER → DANKE. Schließt der Auftraggeber den Kanal vor LOS, startet nichts mehr;
    /// kommt der Hilfsaufruf nie oder zu spät, findet er keinen Kanal und startet ebenfalls nichts.
    /// </summary>
    internal sealed class Starthelfer : IDisposable
    {
        public const string Argument = "--spielstart";
        private const string Kennwort = "FLATOUT2-SPIELSTART-1";
        private const int MaxZeile = 200000;
        /// <summary>Höchstens so lange wartet der Hilfsaufruf je Schritt auf den Auftraggeber (ms). Danach endet er und gibt die Datei frei.</summary>
        private const int FristAntwort = 10000, FristErgebnis = 5000;

        private readonly NamedPipeServerStream kanal;
        private readonly string kennung = Guid.NewGuid().ToString("N");
        private volatile bool geschlossen;

        private Starthelfer()
        {
            SecurityIdentifier ich;
            using (WindowsIdentity id = WindowsIdentity.GetCurrent()) ich = id.User;
            if (ich == null) throw new InvalidOperationException("Benutzerkonto nicht lesbar.");
            var rechte = new PipeSecurity(); // nur das eigene Konto; nötig, damit der Aufruf mit normalen Rechten hineinkommt
            rechte.AddAccessRule(new PipeAccessRule(ich, PipeAccessRights.ReadWrite | PipeAccessRights.Synchronize, AccessControlType.Allow));
            kanal = new NamedPipeServerStream(KanalName(kennung), PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous, 4096, 4096, rechte);
        }

        private static string KanalName(string kennung) { return "FlatOut-2-Controller-Spielstart-" + kennung; }

        /// <summary>Abbrechen: Vor LOS startet danach nichts mehr, nach LOS hält der Hilfsaufruf die Datei selbst fest.</summary>
        public void Dispose()
        {
            geschlossen = true;
            kanal.Dispose();
        }

        /// <summary>
        /// Im UI-Thread aufrufen, kehrt sofort zurück. fertig läuft im UI-Thread: null = Spiel gestartet, sonst der Grund; leer,
        /// wenn der Benutzer ihn schon gesehen hat. Nach Dispose kommt keine Meldung mehr.
        /// </summary>
        public static Starthelfer Starten(string pfad, string pruefwert, string sprache, Control ui, Action<string> fertig)
        {
            return Starten(pfad, pruefwert, sprache, ui, fertig, null);
        }

        /// <param name="aufruf">Nur zum Prüfen: startet den Hilfsaufruf mit diesen Argumenten statt über den Explorer.</param>
        internal static Starthelfer Starten(string pfad, string pruefwert, string sprache, Control ui, Action<string> fertig, Action<string> aufruf)
        {
            var h = new Starthelfer();
            int gemeldet = 0;
            Action<string> melden = delegate (string grund)
            {
                if (h.geschlossen || Interlocked.Exchange(ref gemeldet, 1) != 0) return;
                try { ui.BeginInvoke((MethodInvoker)delegate { if (!h.geschlossen) fertig(grund); }); }
                catch (InvalidOperationException) { } // Programm endet
            };
            var t = new Thread(delegate ()
            {
                string grund;
                try { grund = h.Uebergeben(pfad, pruefwert, sprache); }
                catch (Exception ex) { grund = ex.Message; }
                melden(grund);
            });
            t.IsBackground = true;
            t.Start();
            string args = Argument + " " + Process.GetCurrentProcess().Id.ToString(CultureInfo.InvariantCulture) + " " + h.kennung;
            if (aufruf != null) aufruf(args);
            else ShellOpen.AsNormalUser(Application.ExecutablePath, args, pfad, AppInfo.ExeDirectory, delegate (string problem) { if (problem != null) melden(""); });
            return h;
        }

        /// <summary>Auftraggeber: auf den Hilfsaufruf warten, prüfen, beauftragen. Rückgabe: Grund oder null.</summary>
        private string Uebergeben(string pfad, string pruefwert, string sprache)
        {
            string unbekannt = L.T("Der Hilfsaufruf für den Spielstart hat nicht geantwortet.");
            kanal.WaitForConnection(); // Dispose bricht das Warten ab; die Höchstzeit setzt Spielbetrieb (StartZeit)
            uint client;
            if (!GetNamedPipeClientProcessId(kanal.SafePipeHandle, out client) || !Updater.IsThisExe((int)client))
            {
                Log.Write("Spielstart", "Verbindung von einem anderen Programm abgelehnt.");
                return unbekannt;
            }
            Schreiben(kanal, Kennwort + " " + kennung + " " + pruefwert + " " + Verpacken(pfad) + " " + Verpacken(sprache));
            string antwort = Lesen(kanal);
            if (antwort == "BEREIT")
            {
                if (geschlossen) return unbekannt;
                Schreiben(kanal, "LOS");
                antwort = Lesen(kanal); // so lange, wie Windows nach Administratorrechten fragt
            }
            if (antwort != null)
            {
                try { Schreiben(kanal, "DANKE"); } // Quittung, damit der Hilfsaufruf nicht bis zur Frist wartet
                catch (IOException) { }            // schon beendet, das Ergebnis gilt trotzdem
            }
            if (antwort == "OK") return null;
            return antwort != null && antwort.StartsWith("FEHLER ", StringComparison.Ordinal) ? Auspacken(antwort.Substring(7)) : unbekannt;
        }

        // ------------------------------------------------------------------ Hilfsaufruf

        /// <summary>„--spielstart &lt;Prozess-ID&gt; &lt;Kennung&gt;“: ohne Fenster, ohne Einstellungen, nur mit gültigem Auftrag.</summary>
        public static int Ausfuehren(string[] args)
        {
            try
            {
                int i = Array.IndexOf(args, Argument), pid;
                Guid kennung;
                if (i < 0 || i + 2 >= args.Length || !int.TryParse(args[i + 1], NumberStyles.None, CultureInfo.InvariantCulture, out pid)
                    || !Guid.TryParseExact(args[i + 2], "N", out kennung)) return 2;
                // Der Helfer soll normale Rechte weitergeben, mit erhöhten startet er nichts. Ausnahme: Systeme, auf denen es
                // nachweislich keine normalen Rechte gibt (Benutzerkontensteuerung aus, eingebauter Administrator)
                if (AppInfo.IsElevated && !Updater.AlwaysElevated)
                {
                    Log.Write("Spielstart", "Hilfsaufruf mit Administratorrechten abgelehnt.");
                    return 6;
                }
                // Identification: Die Gegenseite darf nur sehen, wer verbunden ist, nicht mit diesen Rechten handeln
                using (var kanal = new NamedPipeClientStream(".", KanalName(kennung.ToString("N")), PipeDirection.InOut, PipeOptions.Asynchronous, TokenImpersonationLevel.Identification)) // Asynchronous: Schließen bricht Warten ab
                {
                    try { kanal.Connect(3000); }
                    catch (TimeoutException) { return 3; } // Auftrag abgebrochen
                    uint server;
                    if (!GetNamedPipeServerProcessId(kanal.SafePipeHandle, out server) || (int)server != pid || !Updater.IsThisExe(pid)) return 4;
                    string[] a = (MitFrist(kanal, () => Lesen(kanal), FristAntwort) ?? "").Split(' ');
                    if (a.Length != 5 || a[0] != Kennwort || a[1] != kennung.ToString("N")) return 5;
                    L.Set(L.ParseSetting(Auspacken(a[4])));
                    string grund = PruefenUndStarten(kanal, Auspacken(a[3]), a[2]);
                    if (grund == "") return 3;
                    string ergebnis = grund == null ? "OK" : "FEHLER " + Verpacken(grund);
                    try { MitFrist(kanal, () => { Schreiben(kanal, ergebnis); return Lesen(kanal); }, FristErgebnis); } // Quittung oder Ende der Gegenseite
                    catch (IOException) { }
                    catch (TimeoutException) { Log.Write("Spielstart", "Ergebnis vom Auftraggeber nicht abgeholt."); } // am Ergebnis ändert das nichts
                    return grund == null ? 0 : 1;
                }
            }
            catch (IOException) { return 3; } // Auftraggeber beendet
            catch (TimeoutException) { Log.Write("Spielstart", "Der Auftraggeber antwortet nicht, nichts gestartet."); return 7; }
            catch (Exception ex) { Log.Write("Spielstart", ex); return 1; }
        }

        /// <summary>Rückgabe: null = gestartet, leer = abgebrochen, sonst der Grund.</summary>
        private static string PruefenUndStarten(Stream kanal, string pfad, string pruefwert)
        {
            try
            {
                using (SpielZugriff z = Spieldatei.Oeffnen(pfad)) // hält die Datei bis nach dem Start fest
                {
                    if (!string.Equals(Spieldatei.Pruefwert(z.Inhalt, pfad), pruefwert, StringComparison.OrdinalIgnoreCase))
                        return L.T("Die Spieldatei hat sich gerade geändert. Bitte noch einmal starten.");
                    if (MitFrist(kanal, () => { Schreiben(kanal, "BEREIT"); return Lesen(kanal); }, FristAntwort) != "LOS") return "";
                    return Spieldatei.Starten(z.EchterPfad);
                }
            }
            catch (TimeoutException) { throw; }
            catch (Exception ex) { return ex.Message.Length > 0 ? ex.Message : ex.GetType().Name; }
        }

        // ------------------------------------------------------------------ Kanal

        private static string Verpacken(string s) { return "x" + Convert.ToBase64String(Encoding.UTF8.GetBytes(s ?? "")); } // „x“, damit nie etwas Leeres entsteht

        private static string Auspacken(string s) { return s.StartsWith("x", StringComparison.Ordinal) ? Encoding.UTF8.GetString(Convert.FromBase64String(s.Substring(1))) : ""; }

        /// <summary>
        /// Höchstens ms Millisekunden auf den Kanal warten, sonst TimeoutException. Dann schließt es den Kanal; das bricht auch
        /// ein noch laufendes Lesen oder Schreiben ab (überlappt, siehe PipeOptions.Asynchronous). Danach ist er nicht mehr benutzbar.
        /// </summary>
        private static string MitFrist(Stream kanal, Func<string> schritt, int ms)
        {
            Task<string> t = Task.Run(schritt);
            try { if (t.Wait(ms)) return t.Result; }
            catch (AggregateException ex)
            {
                if (ex.InnerException is IOException) throw new IOException(ex.InnerException.Message); // Auftraggeber beendet
                throw new InvalidOperationException(ex.InnerException.Message);
            }
            kanal.Dispose();
            throw new TimeoutException();
        }

        private static void Schreiben(Stream s, string zeile)
        {
            byte[] b = Encoding.ASCII.GetBytes(zeile + "\n");
            s.Write(b, 0, b.Length);
            s.Flush();
        }

        /// <summary>Eine Zeile lesen; null, wenn die Gegenseite geschlossen hat oder die Zeile zu lang ist.</summary>
        private static string Lesen(Stream s)
        {
            var z = new StringBuilder();
            while (z.Length < MaxZeile)
            {
                int b = s.ReadByte();
                if (b < 0) return null;
                if (b == '\n') return z.ToString();
                z.Append((char)b);
            }
            return null;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetNamedPipeClientProcessId(SafePipeHandle pipe, out uint id);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetNamedPipeServerProcessId(SafePipeHandle pipe, out uint id);
    }
}