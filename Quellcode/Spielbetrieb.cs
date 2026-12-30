// FlatOut 2 Controller – Menüs von FlatOut 2 mit dem Controller bedienen
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace FlatOut2Controller
{
    /// <summary>Womit das Programm beginnt.</summary>
    internal enum Startart { Spielen, Einrichten, NachUpdate, Aktualisieren }

    /// <summary>
    /// Ablauf nach dem Start: bei Bedarf die Einrichtung, dann das Spiel starten, Eingaben übersetzen und sich mit dem Spiel
    /// beenden. Updates werden nie während des Spiels installiert, sondern danach; nach einem Update startet das Spiel nicht
    /// von selbst. Solange das Spiel läuft, steht das Symbol im Infobereich.
    /// </summary>
    internal sealed class Spielbetrieb : ApplicationContext
    {
        public const string ZeigenEreignis = "FlatOut2Controller_WestMc002_Zeigen";
        private const int StartZeit = 120000, EndeNachlauf = 3000, ProzessTakt = 1000;

        private readonly Einstellungen einstellungen;
        private readonly ControllerLeser leser = new ControllerLeser();
        private readonly Uebersetzer uebersetzer;
        private readonly System.Windows.Forms.Timer takt = new System.Windows.Forms.Timer();
        private readonly NotifyIcon symbol = new NotifyIcon();
        private readonly ContextMenuStrip menue = new ContextMenuStrip();
        private readonly Control ui = new Control();
        private readonly EventWaitHandle zeigen;
        private readonly RegisteredWaitHandle zeigenWarten;
        private Point menueAnker;
        private Einrichtung fenster;
        private Zustand zustand;
        private int start, zuletztGesehen, letztePruefung;
        private string systemPfad, systemPfadZu; // interner Pfad der Spieldatei und wofür er ermittelt wurde
        private bool fremdGemeldet;
        private int[] spielIds = new int[0];
        private bool laeuft, gestartet, beendet, dialogOffen, fensterWechsel;
        private readonly System.Windows.Forms.Timer updateTakt = new System.Windows.Forms.Timer(), endeTakt = new System.Windows.Forms.Timer();
        /// <summary>Hält die geprüfte Spieldatei gegen Änderungen gesperrt, bis das Spiel nachweislich läuft.</summary>
        private SpielZugriff startSperre;
        /// <summary>Als Administrator: Hilfsaufruf mit normalen Rechten, der prüft, sperrt und startet.</summary>
        private Starthelfer starthelfer;
        /// <summary>
        /// Entweder Spiel oder Installation, nie beides: 0 = frei, 1 = Spiel startet oder läuft, 2 = Update-Skript startet.
        /// Wechsel nur mit Interlocked, weil die Installation in einem anderen Thread läuft.
        /// </summary>
        private int phase;
        private bool updateNachSpiel;
        /// <summary>Automatisch aktualisieren bei offenem Einstellungsfenster: beschäftigt → alle 5 Minuten erneut.</summary>
        private readonly System.Windows.Forms.Timer autoTakt = new System.Windows.Forms.Timer();
        /// <summary>Ein Update ist gerade gescheitert: bis zum nächsten Start nicht von selbst wiederholen, sonst startet das Programm im Kreis neu.</summary>
        private bool autoGesperrt;

        public Spielbetrieb(Einstellungen e, Startart art, bool tray)
        {
            einstellungen = e;
            uebersetzer = new Uebersetzer(new WindowsTasten(SpielIstVorn));
            IntPtr h = ui.Handle;
            GC.KeepAlive(h);

            symbol.Icon = AppInfo.LoadIcon(SystemInformation.SmallIconSize.Width);
            symbol.Text = AppInfo.Name;
            symbol.ContextMenuStrip = menue;
            symbol.MouseClick += delegate (object s, MouseEventArgs m) { if (m.Button == MouseButtons.Left) EinstellungenZeigen(); };
            MenueBauen();
            menue.Opening += delegate (object s, CancelEventArgs c)
            {
                MenueBauen(); // Farben und Status aktuell
                menueAnker = Cursor.Position;
                c.Cancel = false;
            };
            menue.Opened += delegate
            {
                MenuHelper.KeepOnScreen(menue, menueAnker);
                MenuHelper.RoundCorners(menue);
            };

            takt.Interval = 10;
            takt.Tick += delegate { Takt(); };

            // Zweiter Programmstart öffnet hier die Einstellungen
            zeigen = SingleInstance.CreateShowEvent(ZeigenEreignis);
            zeigenWarten = ThreadPool.RegisterWaitForSingleObject(zeigen, delegate
            {
                try { ui.BeginInvoke((MethodInvoker)EinstellungenZeigen); } catch (InvalidOperationException) { }
            }, null, -1, false);

            // erst in der Nachrichtenschleife, damit Meldungen und Beenden von Anfang an funktionieren
            ui.BeginInvoke((MethodInvoker)delegate
            {
                if (art == Startart.Einrichten) EinstellungenZeigen();
                else if (art == Startart.NachUpdate) NachUpdate(tray);
                else if (art == Startart.Aktualisieren) AuftragAusfuehren(tray);
                else SpielStarten();
            });

            // ---------- Updates ----------
            AboutDialog.LiveSettings = einstellungen;
            AboutDialog.StartInstall = delegate { ui.BeginInvoke((MethodInvoker)UpdateInstallieren); };
            Updater.ExitRequested += delegate { BeendenFuerUpdate(); };
            Updater.StartErlaubt = InstallationBeginnen;
            Updater.StartGescheitert = delegate { Interlocked.CompareExchange(ref phase, 0, 2); };
            // still kurz nach jedem Start, danach alle 6 Stunden (dann höchstens alle 20 Stunden)
            updateTakt.Interval = 15000;
            updateTakt.Tick += delegate
            {
                bool amStart = updateTakt.Interval == 15000;
                updateTakt.Interval = 6 * 60 * 60 * 1000;
                if (!einstellungen.UpdateCheck || Einstellungen.LadeFehler != null) return;
                if (amStart || Updater.Due(einstellungen)) Updater.CheckAsync(einstellungen, ui, false, null);
            };
            updateTakt.Start();
            Updater.AvailableChanged += delegate { ui.BeginInvoke((MethodInvoker)AutoAktualisieren); };
            Updater.AdminAbgelehnt = delegate (string version)
            {
                ui.BeginInvoke((MethodInvoker)delegate { einstellungen.UpdateAbgelehnt = version; einstellungen.Save(); });
            };
            autoTakt.Interval = 5 * 60 * 1000;
            autoTakt.Tick += delegate { autoTakt.Stop(); AutoAktualisieren(); };
            // nach einem Update-Versuch am Spielende: beenden, sobald keine Meldung und kein Dialog mehr offen ist
            Application.EnterThreadModal += delegate { dialogOffen = true; };
            Application.LeaveThreadModal += delegate { dialogOffen = false; };
            endeTakt.Interval = 300;
            endeTakt.Tick += delegate
            {
                if (dialogOffen) return;
                endeTakt.Stop();
                Beenden();
            };
        }

        // ------------------------------------------------------------------ Fenster und Menü

        private void EinstellungenZeigen()
        {
            if (beendet) return;
            if (fenster != null)
            {
                fenster.WindowState = FormWindowState.Normal;
                fenster.Activate();
                return;
            }
            fenster = new Einrichtung(einstellungen, !laeuft);
            fenster.UpdateErlaubt = UpdateErlaubt;
            fenster.NachSpeichern += delegate { ui.BeginInvoke((MethodInvoker)AutoAktualisieren); };
            fenster.SpracheGeaendert += delegate { ui.BeginInvoke((MethodInvoker)FensterNeu); };
            fenster.FormClosed += delegate (object s, FormClosedEventArgs e)
            {
                bool spielen = fenster.Spielen;
                fenster = null;
                if (laeuft || fensterWechsel) return;
                if (spielen) ui.BeginInvoke((MethodInvoker)SpielStarten);
                else Beenden();
            };
            fenster.Show();
            fenster.Activate();
        }

        /// <summary>Neue Sprache: Fenster einmal neu aufbauen, die Meldung „Gespeichert“ bleibt sichtbar.</summary>
        private void FensterNeu()
        {
            if (fenster == null) return;
            fensterWechsel = true;          // vor dem Spielstart nicht beenden
            fenster.OhneRueckfrageSchliessen();
            fensterWechsel = false;
            EinstellungenZeigen();
            fenster.Melden(L.T("Gespeichert"), StatusKind.Success);
        }

        private void MenueBauen()
        {
            TrayMenue.Aufbauen(menue, MenueKopf, EinstellungenZeigen, Updater.Available == null ? null : (MethodInvoker)UpdateInstallieren, InfoZeigen, Beenden);
        }

        private void InfoZeigen() { AboutDialog.ShowFor(fenster); }

        private void MenueKopf(MenuHeader kopf)
        {
            kopf.Badge = AppInfo.IsElevated ? "ADMIN" : null;
            if (Updater.Available != null)
            {
                kopf.VersionHighlight = true;
                kopf.Version += " \u2192 " + AppInfo.ShortVersion(Updater.Available.Version);
            }
            if (!gestartet) { kopf.StatusColor = MenuHeader.StatusOff; kopf.Status = L.T("Wartet auf FlatOut 2"); }
            else if (!zustand.Verbunden) { kopf.StatusColor = MenuHeader.StatusAttention; kopf.Status = L.T("Kein Controller gefunden"); }
            else { kopf.StatusColor = MenuHeader.StatusActive; kopf.Status = L.F("Aktiv · {0}", ControllerLeser.BauartName(zustand.Bauart)); }
        }

        // ------------------------------------------------------------------ Updates

        /// <summary>Update von Hand (Tray-Menü, Info-Fenster).</summary>
        private void UpdateInstallieren()
        {
            if (beendet || !UpdateErlaubt() || fenster != null && !fenster.DarfVerwerfen()) return;
            Updater.InstallInteractive(fenster, ui, null);
        }

        /// <summary>
        /// „Automatisch aktualisieren“ bei offenem Einstellungsfenster ohne Spiel. Während des Spiels nie, danach übernimmt
        /// SpielZuEnde.
        /// </summary>
        private void AutoAktualisieren()
        {
            if (beendet || autoGesperrt || fenster == null || laeuft || phase != 0) return;
            if (!einstellungen.UpdateCheck || !einstellungen.AutoInstall || Einstellungen.LadeFehler != null) return;
            ReleaseInfo r = Updater.Available;
            if (r == null || r.Version == einstellungen.UpdateAbgelehnt || Updater.Busy) return;
            // mit Administratorrechten: mit normalen Rechten neu starten und dort installieren
            bool neustart = Updater.OnlyElevationBlocks();
            if (!neustart && !Updater.CanInstall()) return;
            autoTakt.Stop();
            if (dialogOffen || menue.Visible || !fenster.Untaetig || Spieldatei.SpielLaeuft(einstellungen.SpielPfad)) { autoTakt.Start(); return; }
            if (neustart)
            {
                if (Updater.RestartUnelevated(false, r)) BeendenFuerUpdate(); else autoGesperrt = true;
                return;
            }
            bool begonnen = Updater.InstallSilently(ui, false, delegate
            {
                if (beendet) return;
                if (fenster != null) fenster.UpdateLaedt(false);
                // Lief inzwischen das Spiel, ist es nur verschoben. Nach einem Fehler erst beim nächsten Start wieder (Richtlinien, 30.12.2026)
                if (Spieldatei.SpielLaeuft(einstellungen.SpielPfad)) autoTakt.Start(); else autoGesperrt = true;
            });
            if (begonnen) fenster.UpdateLaedt(true); else autoTakt.Start();
        }

        /// <summary>Vor jedem Update von Hand: Während Start und Spiel zurückstellen und den Benutzer informieren.</summary>
        private bool UpdateErlaubt()
        {
            string text = null;
            if (phase == 1 && gestartet && fenster != null)
            {
                SpielSuchen(); // Das Spiel kann schon zu Ende sein, nur dieses Fenster ist noch offen
                if (spielIds.Length == 0) Interlocked.CompareExchange(ref phase, 0, 1);
            }
            if (phase == 1)
            {
                updateNachSpiel = true; // danach auf jeden Fall noch einmal anbieten
                text = L.T("FlatOut 2 läuft noch. Das Update wird nach dem Spiel angeboten.");
            }
            else if (Spieldatei.SpielLaeuft(einstellungen.SpielPfad)) text = L.T("FlatOut 2 läuft noch. Bitte zuerst das Spiel beenden.");
            if (text == null) return true;
            MessageBox.Show(text, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return false;
        }

        /// <summary>Unmittelbar vor dem Update-Skript, im Thread der Installation: Grund, warum nicht, oder null.</summary>
        private string InstallationBeginnen()
        {
            if (Interlocked.CompareExchange(ref phase, 2, 0) != 0) return L.T("FlatOut 2 läuft noch. Bitte zuerst das Spiel beenden.");
            if (!Spieldatei.SpielLaeuft(einstellungen.SpielPfad)) return null;
            Interlocked.CompareExchange(ref phase, 0, 2);
            return L.T("FlatOut 2 läuft noch. Bitte zuerst das Spiel beenden.");
        }

        /// <summary>
        /// Das Spiel ist zu Ende. Neue Version bekannt: automatisch installieren oder einmal je Version fragen. Danach beenden.
        /// </summary>
        private void SpielZuEnde()
        {
            takt.Stop();
            uebersetzer.EndgueltigLoslassen();
            Interlocked.CompareExchange(ref phase, 0, 1);
            ReleaseInfo r = Updater.Available;
            if (r == null || Einstellungen.LadeFehler != null || Updater.Busy) { Beenden(); return; }
            if (einstellungen.UpdateCheck && einstellungen.AutoInstall && !autoGesperrt && r.Version != einstellungen.UpdateAbgelehnt)
            {
                if (Updater.OnlyElevationBlocks()) { Updater.RestartUnelevated(true, r); Beenden(); return; }
                if (Updater.InstallSilently(ui, true, delegate { Beenden(); })) return;
            }
            if (r.Version == einstellungen.UpdateGefragt && !updateNachSpiel) { Beenden(); return; }
            einstellungen.UpdateGefragt = r.Version;
            einstellungen.Save();
            bool laedt = false;
            Updater.InstallInteractive(null, ui, delegate (bool an) { laedt = true; if (!an) endeTakt.Start(); });
            if (!laedt) Beenden();
        }

        /// <summary>Neustart durch das Update-Skript: weiterarbeiten, wenn das Spiel läuft, sonst Ergebnis zeigen; nie das Spiel starten.</summary>
        private void NachUpdate(bool tray)
        {
            string ergebnis = Updater.LastResult(Programm.UpdateAttempt);
            bool ok = ergebnis != null && ergebnis.StartsWith("OK ", StringComparison.Ordinal);
            if (!ok) { autoGesperrt = true; Log.Write("Update", ergebnis ?? "Kein Ergebnis des Updates gefunden."); }
            string text = ok ? L.F("Version {0} ist installiert.", AppInfo.ShortVersion(ergebnis.Substring(3).Trim()))
                : ergebnis != null && ergebnis.StartsWith("ZURUECK", StringComparison.Ordinal) ? L.T("Vorherige Version wiederhergestellt")
                : L.T("Update nicht installiert – die bisherige Version läuft weiter. Einzelheiten stehen im Fehlerprotokoll.");
            if (Spieldatei.Vorhanden(einstellungen.SpielPfad)) SpielSuchen();
            if (spielIds.Length > 0) { SpielStarten(); return; }
            if (tray)
            {
                if (!ok) MessageBox.Show(text, AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                Beenden();
                return;
            }
            EinstellungenZeigen();
            fenster.Melden(text, ok ? StatusKind.Success : StatusKind.Warning);
        }

        /// <summary>
        /// „--aktualisieren“: genau das Release installieren, dem die Instanz mit Administratorrechten zugestimmt hat. Kommt es
        /// nicht dazu, den Grund melden und wie nach einem Update weitermachen.
        /// </summary>
        private void AuftragAusfuehren(bool tray)
        {
            Action<string> ende = delegate (string grund)
            {
                Programm.InstallNow = false;
                autoGesperrt = true;
                Log.Write("Update", "Updateauftrag beendet ohne Installation: " + grund);
                MessageBox.Show(L.F("Update nicht installiert – FlatOut 2 Controller läuft in der bisherigen Version weiter.\n\n{0}", grund),
                    AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                if (tray) Beenden(); else EinstellungenZeigen();
            };
            if (Programm.OldInstanceUnclear || AppInfo.IsElevated) { ende(L.T("Die bisherige Instanz hat sich nicht nachweislich beendet.")); return; }
            Updater.CheckAsync(einstellungen, ui, true, delegate (UpdateStatus stand)
            {
                ReleaseInfo r = Updater.Available;
                if (r == null || !Updater.CanInstall() || Updater.Busy) { ende(r == null ? stand.Title : L.T("Das Update lässt sich gerade nicht installieren.")); return; }
                if (r.Version != Programm.ApprovedVersion || !string.Equals(r.Sha256, Programm.ApprovedSha256, StringComparison.OrdinalIgnoreCase))
                {
                    ende(L.T("Inzwischen gibt es ein anderes Update. Bitte die Aktualisierung noch einmal starten."));
                    return;
                }
                if (!Updater.InstallSilently(ui, tray, ende)) ende(L.T("Das Update lässt sich gerade nicht installieren."));
            });
        }

        private void BeendenFuerUpdate()
        {
            laeuft = true; // Schließen soll nicht noch einmal beenden
            if (fenster != null) fenster.OhneRueckfrageSchliessen();
            Beenden();
        }

        // ------------------------------------------------------------------ Spiel

        private void SpielStarten()
        {
            if (Updater.Busy || Interlocked.CompareExchange(ref phase, 1, 0) == 2)
            {
                // Spiel und Installation schließen sich aus
                MessageBox.Show(L.T("Gerade wird ein Update installiert. Bitte das Spiel danach starten."), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Information);
                if (!beendet) EinstellungenZeigen();
                return;
            }
            laeuft = true;
            start = Environment.TickCount;
            symbol.Visible = true;
            SpielSuchen();
            if (spielIds.Length == 0)       // sonst läuft das Spiel schon
            {
                bool abgelehnt;
                string fehler = PruefenUndStarten(out abgelehnt);
                if (abgelehnt)
                {
                    laeuft = false;
                    Interlocked.CompareExchange(ref phase, 0, 1);
                    symbol.Visible = false;
                    EinstellungenZeigen();
                    return;
                }
                if (fehler != null)
                {
                    StartGescheitert(fehler);
                    Beenden();
                    return;
                }
            }
            takt.Start();
        }

        /// <summary>
        /// Nur die bestätigte Spieldatei starten. Haben sich Pfad oder Inhalt seit der Bestätigung geändert, vorher fragen.
        /// Wer startet, hält die Datei von der Prüfung bis zum Prozess gegen Änderungen fest: normalerweise dieses Programm, mit
        /// Administratorrechten der Starthelfer, der dafür noch einmal selbst prüft. Rückgabe: Grund oder null.
        /// </summary>
        private string PruefenUndStarten(out bool abgelehnt)
        {
            abgelehnt = false;
            string pfad = einstellungen.SpielPfad;
            try
            {
                SperreLoesen(); // von einem früheren Startversuch
                startSperre = Spieldatei.Oeffnen(pfad);
                systemPfad = startSperre.SystemPfad; // genau diese Datei später am Prozess erkennen
                systemPfadZu = pfad;
                string wert = Spieldatei.Pruefwert(startSperre.Inhalt, pfad);
                if (!string.Equals(wert, einstellungen.SpielPruefwert, StringComparison.OrdinalIgnoreCase))
                {
                    if (MessageBox.Show(L.F("Diese Spieldatei ist noch nicht bestätigt oder hat sich geändert, zum Beispiel durch einen Patch:\n{0}\n\nDiese Datei starten?", pfad),
                        AppInfo.Name, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                    {
                        SperreLoesen();
                        abgelehnt = true;
                        return null;
                    }
                    einstellungen.SpielPruefwert = wert;
                    string fehler = einstellungen.Speichern();
                    if (fehler != null) Log.Write("Spieldatei", "Bestätigung nicht gespeichert: " + fehler);
                }
                if (!AppInfo.IsElevated) return Spieldatei.Starten(startSperre.EchterPfad); // ohne Umleitungen, seine Ordner sind festgehalten
                SperreLoesen();
                starthelfer = Starthelfer.Starten(pfad, wert, einstellungen.Sprache, ui, delegate (string grund)
                {
                    if (grund == null || gestartet || beendet) return; // gestartet: Takt findet den Prozess
                    if (grund.Length > 0) StartGescheitert(grund);
                    Beenden();
                });
                return null;
            }
            catch (Exception ex) { return ex.Message; }
        }

        private static void StartGescheitert(string grund)
        {
            Log.Write("Spielstart", grund);
            MessageBox.Show(L.F("FlatOut 2 konnte nicht gestartet werden:\n{0}", grund), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        private void SperreLoesen()
        {
            if (startSperre == null) return;
            startSperre.Dispose();
            startSperre = null;
        }

        private void Takt()
        {
            int jetzt = Environment.TickCount;
            if (unchecked(jetzt - letztePruefung) >= ProzessTakt)
            {
                SpielSuchen();
                if (!gestartet && unchecked(jetzt - start) > StartZeit)
                {
                    takt.Stop();
                    MessageBox.Show(L.F("FlatOut 2 ist nach {0} Sekunden nicht gestartet.", StartZeit / 1000), AppInfo.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    Beenden();
                    return;
                }
                // offene Einstellungen nicht mit dem Spiel schließen, sonst gingen Änderungen verloren
                if (gestartet && spielIds.Length == 0 && fenster == null && unchecked(jetzt - zuletztGesehen) > EndeNachlauf)
                {
                    SpielZuEnde();
                    return;
                }
            }
            zustand = leser.Lesen();
            uebersetzer.Aktualisieren(zustand, einstellungen, jetzt, SpielIstVorn());
        }

        private void SpielSuchen()
        {
            letztePruefung = Environment.TickCount;
            string pfad = einstellungen.SpielPfad;
            if (systemPfad == null || systemPfadZu != pfad) { systemPfad = Spieldatei.SystemPfad(pfad); systemPfadZu = pfad; }
            bool fremde;
            spielIds = Spieldatei.Prozesse(systemPfad, out fremde);
            if (fremde && !fremdGemeldet)
            {
                fremdGemeldet = true;
                Log.Write("Spiel suchen", "Ein Prozess mit dem Namen des Spiels läuft nicht aus der Spieldatei oder ist nicht prüfbar.");
            }
            if (spielIds.Length > 0) { SperreLoesen(); gestartet = true; zuletztGesehen = letztePruefung; }
        }

        private bool SpielIstVorn()
        {
            if (spielIds.Length == 0) return false;
            uint id;
            GetWindowThreadProcessId(GetForegroundWindow(), out id);
            return Array.IndexOf(spielIds, (int)id) >= 0;
        }

        private void Beenden()
        {
            if (beendet) return;
            if (fenster != null)
            {
                laeuft = true;              // Schließen soll nicht noch einmal beenden
                fenster.Close();            // fragt bei ungespeicherten Änderungen
                if (fenster != null) return;
            }
            takt.Stop();
            uebersetzer.EndgueltigLoslassen();
            beendet = true;
            if (starthelfer != null) starthelfer.Dispose(); // noch nicht begonnen: Dann startet auch nichts mehr
            updateTakt.Stop();
            autoTakt.Stop();
            endeTakt.Stop();
            SperreLoesen();
            zeigenWarten.Unregister(null);
            zeigen.Dispose();
            symbol.Visible = false;
            symbol.Dispose();
            ExitThread();
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetForegroundWindow();

        [DllImport("user32.dll")]
        private static extern uint GetWindowThreadProcessId(IntPtr fenster, out uint prozess);
    }

    /// <summary>Tray-Menü im einheitlichen Aufbau: Kopf, Einstellungen, Info, Beenden (Vorlage WindowGrid).</summary>
    internal static class TrayMenue
    {
        public static void Aufbauen(ContextMenuStrip m, Action<MenuHeader> kopfFuellen, MethodInvoker einstellungen, MethodInvoker update, MethodInvoker info, MethodInvoker beenden)
        {
            float k;
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) k = g.DpiX / 96f;
            MenuTheme t = MenuTheme.Current();
            var alt = new ToolStripItem[m.Items.Count];
            m.Items.CopyTo(alt, 0);
            m.Items.Clear();
            foreach (ToolStripItem x in alt) x.Dispose();
            m.Renderer = new ModernRenderer(t, k);
            m.Font = new Font("Segoe UI", 9.5f);
            m.ShowCheckMargin = false;
            m.ShowImageMargin = true;
            m.ShowItemToolTips = false;
            if (Environment.OSVersion.Version.Build >= 22000) m.DropShadowEnabled = false; // Windows 11 zeichnet selbst einen Schatten
            m.ImageScalingSize = new Size((int)(36 * k), (int)(16 * k));
            m.Padding = new Padding(0, (int)(4 * k), 0, (int)(4 * k));

            Image bild = null;
            using (Icon icon = AppInfo.LoadIcon(64))
                try { bild = Theme.IconToBitmap(icon, (int)(64 * k)); } catch (Exception ex) { Log.Write("Menü", ex); }
            var kopf = new MenuHeader(t, k, bild);
            kopf.Title = AppInfo.Name;
            kopf.Version = "v" + AppInfo.ShownVersion;
            kopfFuellen(kopf);
            kopf.Size = kopf.GetPreferredSize(Size.Empty); // ohne feste Größe überlagert der erste Eintrag den Kopf
            m.Items.Add(kopf);
            m.Items.Add(new ToolStripSeparator());
            GlyphMenuItem e = Eintrag(m, t, k, L.T("Einstellungen …"), MenuHelper.Settings, einstellungen);
            e.Font = new Font(m.Font, FontStyle.Bold);
            m.Items.Add(e);
            m.Items.Add(new ToolStripSeparator());
            if (update != null)
            {
                GlyphMenuItem u = Eintrag(m, t, k, L.F("Update auf {0} installieren …", AppInfo.ShortVersion(Updater.Available.Version)), MenuHelper.Download, update);
                u.Font = new Font(m.Font, FontStyle.Bold);
                m.Items.Add(u);
            }
            m.Items.Add(Eintrag(m, t, k, L.F("Info über {0}", AppInfo.Name), MenuHelper.Info, info));
            m.Items.Add(Eintrag(m, t, k, L.T("Beenden"), MenuHelper.Power, beenden));
            m.Items.Add(new MenuSpacer((int)(6 * k)));
        }

        public static GlyphMenuItem Eintrag(ContextMenuStrip m, MenuTheme t, float k, string text, char zeichen, MethodInvoker aktion)
        {
            var e = new GlyphMenuItem(text);
            int rand = (int)(5 * k);
            e.Padding = new Padding(0, rand, (int)(8 * k), rand);
            e.FixedHeight = TextRenderer.MeasureText("Ag", m.Font).Height + (int)(8 * k);
            if (zeichen != '\0') e.Glyph = MenuHelper.Glyph(zeichen, t.Text, (int)(16 * k));
            e.Image = MenuHelper.Blank((int)(36 * k), (int)(16 * k)); // reserviert die Symbolspalte
            e.ImageScaling = ToolStripItemImageScaling.None;
            e.Click += delegate { aktion(); };
            return e;
        }
    }
}