// FlatOut 2 Controller – Menüs von FlatOut 2 mit dem Controller bedienen
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Windows.Forms;
using Microsoft.Win32;

namespace FlatOut2Controller
{
    /// <summary>
    /// Einstellungsfenster: Sprache, Spieldatei, Steuerung und Knopfbelegung. Vor dem Spielstart steht rechts unten
    /// „Speichern“ und „Speichern und spielen“, bei laufendem Spiel nur „Speichern“. Feste Größe, weil nichts darin wachsen kann; ist der
    /// Bildschirm zu niedrig, lassen sich die Karten verschieben und die Knöpfe bleiben sichtbar.
    /// Alle Maße laufen über S() (AutoScaleMode.None), sonst skaliert Windows Forms bei 175 % doppelt (Fehler aus 1.0).
    /// </summary>
    internal sealed class Einrichtung : Form
    {
        private const int Breite = 976, Rand = 28, Spalte = 452, Zeile = 56, Oben = 92, Inhalt = 562;

        private readonly Einstellungen original, neu;
        private readonly bool vorStart;
        private readonly float k;
        private readonly ControllerLeser leser = new ControllerLeser();
        private readonly Timer takt = new Timer(), statusZeit = new Timer();
        private readonly ModernToolTip tipps = new ModernToolTip();
        private readonly TextField pfad = new TextField();
        private readonly ToggleSwitch stick = new ToggleSwitch(), automatik = new ToggleSwitch(), pruefen = new ToggleSwitch(), installieren = new ToggleSwitch();
        private readonly Panel flaeche = new Panel();
        private readonly UpdateBar leiste;
        private readonly SignatureFooter footer;
        private bool leisteAn;
        /// <summary>„Später“ oder „Jetzt aktualisieren“ gewählt: In diesem Fenster nicht mehr von selbst aktualisieren.</summary>
        private bool zurueckgestellt;
        private readonly ModernButton sprache, abbrechen, nurSpeichern, speichern;
        private readonly Label verbunden;
        private readonly KnopfFeld[] felder = new KnopfFeld[Einstellungen.AnzahlAktionen];
        private readonly ModernButton[] aendern = new ModernButton[Einstellungen.AnzahlAktionen];
        private readonly StatusLine status;
        private readonly PictureBox logo = new PictureBox();
        private ContextMenuStrip sprachMenue;
        private bool istXbox = true, erstLoslassen, verwerfen, gespeichert;
        /// <summary>Zuletzt erkannter Controller; bleibt nach dem Abziehen stehen.</summary>
        private Bauart bauart = Bauart.Xbox;
        private int warteAuf = -1;
        /// <summary>Die Spieldatei wurde über „Durchsuchen“ ausgewählt; Speichern bestätigt sie dann, auch bei gleichem Pfad.</summary>
        private bool ausgewaehlt;

        /// <summary>„Speichern und spielen“ wurde gewählt.</summary>
        public bool Spielen { get; private set; }
        public event EventHandler SpracheGeaendert;
        /// <summary>Gespeichert, das Fenster bleibt offen (danach sofort automatisch aktualisieren, falls eingeschaltet).</summary>
        public event EventHandler NachSpeichern;
        /// <summary>Fragt vor einem Update, ob das Spiel läuft, und informiert den Benutzer.</summary>
        public Func<bool> UpdateErlaubt;

        public Einrichtung(Einstellungen e, bool vorStart)
        {
            original = e;
            neu = e.Kopie();
            this.vorStart = vorStart;
            using (Graphics g = CreateGraphics()) k = g.DpiX / 96f;

            AutoScaleMode = AutoScaleMode.None;
            Text = L.F("{0} – Einstellungen", AppInfo.Name);
            Icon = AppInfo.LoadIcon(32);
            FormBorderStyle = FormBorderStyle.Sizable; // feste Größe in OnLoad (Regel „Fensterrahmen“)
            SizeGripStyle = SizeGripStyle.Hide;
            MaximizeBox = false;
            Font = Theme.UiFont(13.5f * k, FontStyle.Regular);
            KeyPreview = true;
            DoubleBuffered = true;

            KopfBauen();
            flaeche.AutoScroll = true;
            Controls.Add(flaeche);
            int links = Rand, rechts = Rand + Spalte + 16, oben = 0;

            // ---------- Allgemein ----------
            Card karte = Karte(L.T("Allgemein"), links, oben, 114);
            Titel(karte, 48, L.T("Sprache"), L.T("Sprache der Oberfläche"));
            sprache = Knopf(karte, "", null, ButtonKind.Row);
            sprache.HasDropDown = true;
            sprache.Bounds = Rechts(200, 48, 32);
            sprache.Click += delegate { SprachMenue(); };
            SpracheAnzeigen();

            // ---------- Spiel ----------
            karte = Karte(L.T("Spiel"), links, oben + 128, 138);
            Titel(karte, 42, L.T("Spieldatei"), L.T("Die Datei FlatOut2.exe im Spielordner"));
            pfad.Font = Theme.UiFont(13f * k, FontStyle.Regular);
            pfad.Bounds = new Rectangle(S(18), S(90), S(Spalte - 36 - 32 - 8), S(32));
            pfad.MaxLength = 400;
            pfad.Text = neu.SpielPfad;
            karte.Controls.Add(pfad);
            ModernButton suchen = Knopf(karte, "", "\uE838", ButtonKind.Icon);
            suchen.Bounds = new Rectangle(S(Spalte - 18 - 32), S(90), S(32), S(32));
            suchen.AccessibleName = L.T("Durchsuchen …");
            tipps.SetToolTip(suchen, L.T("Durchsuchen …"));
            suchen.Click += delegate { SpielWaehlen(); };

            // ---------- Updates ----------
            karte = Karte(L.T("Updates"), links, oben + 280, 170);
            Titel(karte, 48, L.T("Automatisch prüfen"), L.T("Kurz nach jedem Start auf GitHub nachsehen"));
            Schalter(karte, pruefen, 48, neu.UpdateCheck);
            Titel(karte, 48 + Zeile, L.T("Automatisch aktualisieren"), L.T("Ohne Rückfrage, nie während des Spiels"));
            Schalter(karte, installieren, 48 + Zeile, neu.AutoInstall);
            installieren.Enabled = pruefen.Checked;
            pruefen.CheckedChanged += delegate { installieren.Enabled = pruefen.Checked; };

            // ---------- Controller ----------
            karte = Karte(L.T("Controller"), rechts, oben, Inhalt);
            int bw = Math.Max(BreiteFuer(L.T("Standard"), "\uE7A7"), Math.Max(BreiteFuer(L.T("Ändern"), "\uE70F"), BreiteFuer(L.T("Abbrechen"), null)));
            verbunden = Titel(karte, 48, L.T("Verbindung"), " ");
            ModernButton standard = Knopf(karte, L.T("Standard"), "\uE7A7", ButtonKind.Row);
            standard.Bounds = new Rectangle(S(Spalte - 18) - bw, S(48 + 6), bw, S(32));
            tipps.SetToolTip(standard, L.T("Standardbelegung für den angeschlossenen Controller"));
            standard.Click += delegate
            {
                warteAuf = -1;
                if (istXbox) neu.Xbox = Einstellungen.Standard(true); else neu.Andere = Einstellungen.StandardFuer(bauart);
                BelegungPruefen();
            };
            string[,] texte =
            {
                { L.T("Bestätigen"), L.T("Taste Enter") }, { L.T("Zurück"), L.T("Taste Esc") },
                { L.T("Löschen"), L.T("Taste Entf") }, { L.T("Pause im Rennen"), L.T("Taste Esc") }
            };
            for (int i = 0; i <= (int)Aktion.Pause; i++) Zuordnung(karte, i, 48 + (i + 1) * Zeile, texte[i, 0], texte[i, 1], bw);
            Titel(karte, 48 + 5 * Zeile, L.T("Linker Stick wie Steuerkreuz"), L.T("Der linke Stick bewegt die Auswahl im Menü"));
            Schalter(karte, stick, 48 + 5 * Zeile, neu.StickAlsRichtung);
            Zuordnung(karte, (int)Aktion.Gas, 48 + 6 * Zeile, L.T("Gas"), L.T("Nicht auf Zurück oder Pause"), bw);
            Zuordnung(karte, (int)Aktion.Bremse, 48 + 7 * Zeile, L.T("Bremse"), L.T("Nicht auf Zurück oder Pause"), bw);
            Titel(karte, 48 + 8 * Zeile, L.T("Beim Fahren nur Pause"), L.T("3 Sekunden nach Gas und Bremse gilt wieder das Menü"));
            Schalter(karte, automatik, 48 + 8 * Zeile, neu.Fahrautomatik);

            // ---------- Hinweisleiste „Neue Version“ ----------
            leiste = new UpdateBar(k);
            leiste.Bounds = new Rectangle(S(Rand), S(Oben - 6), S(2 * Spalte + 16), S(52));
            leiste.Visible = false;
            leiste.Install.Click += delegate
            {
                zurueckgestellt = true;
                if (UpdateErlaubt != null && !UpdateErlaubt() || !DarfVerwerfen()) return;
                Updater.InstallInteractive(this, this, UpdateLaedt);
            };
            leiste.Page.Click += delegate { Updater.OpenPage(); };
            leiste.Later.Click += delegate { zurueckgestellt = true; LeisteZeigen(false); };
            Controls.Add(leiste);

            // ---------- Statuszeile und Knöpfe (Höhe setzt Anordnen) ----------
            const int fuss = 0;
            abbrechen = Knopf(this, L.T("Abbrechen"), null, ButtonKind.Footer);
            speichern = Knopf(this, vorStart ? L.T("Speichern und spielen") : L.T("Speichern"), vorStart ? "\uE768" : "\uE74E", ButtonKind.Footer);
            speichern.Primary = true;
            int fw = ModernButton.SameWidth(k, abbrechen, speichern), schmal = fw, links2 = S(Breite - Rand) - fw;
            if (vorStart)
            {
                // schmaler als der Hauptknopf, damit die Statuszeile Platz behält
                nurSpeichern = Knopf(this, L.T("Speichern"), "\uE74E", ButtonKind.Footer);
                fw = ModernButton.SameWidth(k, speichern);
                schmal = ModernButton.SameWidth(k, abbrechen, nurSpeichern);
                links2 = S(Breite - Rand) - fw - S(10) - schmal;
                nurSpeichern.Bounds = new Rectangle(links2, S(fuss), schmal, S(36));
                nurSpeichern.Click += delegate { Speichern(false); };
            }
            speichern.Bounds = new Rectangle(S(Breite - Rand) - fw, S(fuss), fw, S(36));
            abbrechen.Bounds = new Rectangle(links2 - S(10) - schmal, S(fuss), schmal, S(36));
            // nach dem Speichern heißt der Knopf „Schließen“ und fragt bei neuen Änderungen nach
            abbrechen.Click += delegate { Abbrechen(); };
            speichern.Click += delegate { Speichern(vorStart); };
            status = new StatusLine(k);
            status.Bounds = new Rectangle(S(Rand), S(fuss), abbrechen.Left - S(10) - S(Rand), S(36));
            status.Visible = false;
            Controls.Add(status);
            footer = new SignatureFooter(k);
            footer.Bounds = new Rectangle(0, 0, S(Breite), S(64));
            Controls.Add(footer);
            Anordnen(Screen.FromPoint(Cursor.Position));
            Updater.AvailableChanged += UpdateGefunden;
            LeisteZeigen(!Demo.Active);

            statusZeit.Interval = 5000;
            statusZeit.Tick += delegate { statusZeit.Stop(); BelegungPruefen(); };
            automatik.CheckedChanged += delegate { BelegungPruefen(); };

            Farben();
            SystemEvents.UserPreferenceChanged += FarbenGeaendert;
            takt.Interval = 30;
            takt.Tick += delegate { Takt(); };
            Takt();
            BelegungPruefen();
            string pfadProblem = Demo.Active || neu.SpielPfad.Length == 0 ? null : Spieldatei.PfadProblem(neu.SpielPfad);
            if (pfadProblem != null) Melden(pfadProblem, StatusKind.Warning);
            takt.Start();
        }

        // ------------------------------------------------------------------ Aufbau

        private int S(float v) { return (int)Math.Round(v * k); }

        /// <summary>Senkrechte Aufteilung: Kopf, Hinweisleiste, Karten, Knöpfe, Footer – höchstens so hoch wie der Bildschirm.</summary>
        private void Anordnen(Screen schirm)
        {
            bool fest = MaximumSize != Size.Empty;
            MinimumSize = MaximumSize = Size.Empty;
            int rahmen = Height - ClientSize.Height, y = S(Oben) + (leisteAn ? S(58) : 0), unten = S(18 + 36 + 10 + 64);
            int hoehe = Math.Max(S(200), Math.Min(S(Inhalt) + 1, schirm.WorkingArea.Height - rahmen - y - unten));
            flaeche.Bounds = new Rectangle(0, y, S(Breite), hoehe);
            y += hoehe + S(18);
            abbrechen.Top = speichern.Top = status.Top = y;
            if (nurSpeichern != null) nurSpeichern.Top = y;
            footer.Top = y + S(36 + 10);
            ClientSize = new Size(S(Breite), footer.Bottom);
            if (!fest) return;
            Rectangle r = schirm.WorkingArea;
            Top = Math.Max(r.Top, Math.Min(Top, r.Bottom - Height));
            MinimumSize = MaximumSize = Size;
        }

        /// <summary>Automatisch aktualisieren stört nicht: nichts Ungespeichertes, keine Eingabe offen, nicht auf später verschoben.</summary>
        public bool Untaetig { get { return !zurueckgestellt && warteAuf < 0 && (sprachMenue == null || !sprachMenue.Visible) && !Geaendert; } }

        /// <summary>Während ein Update lädt, nichts ändern lassen: Es ginge beim Beenden verloren.</summary>
        public void UpdateLaedt(bool laedt)
        {
            if (IsDisposed) return;
            LeisteZeigen(true);
            leiste.Install.Enabled = leiste.Page.Enabled = leiste.Later.Enabled = !laedt;
            flaeche.Enabled = abbrechen.Enabled = speichern.Enabled = !laedt;
            if (nurSpeichern != null) nurSpeichern.Enabled = !laedt;
            if (laedt) { leiste.NewVersion = null; leiste.Text = L.F("Lade Version {0} …", AppInfo.ShortVersion(Updater.Available.Version)); }
        }

        private void UpdateGefunden(object s, EventArgs e) { if (!IsDisposed) LeisteZeigen(true); }

        private void LeisteZeigen(bool an)
        {
            ReleaseInfo r = Updater.Available;
            an = an && r != null;
            if (an)
            {
                leiste.NewVersion = AppInfo.ShortVersion(r.Version);
                leiste.Installed = AppInfo.DisplayVersion;
                leiste.Text = L.F("Neue Version {0} verfügbar – installiert ist {1}.", leiste.NewVersion, leiste.Installed);
            }
            if (an == leisteAn) return;
            leisteAn = an;
            leiste.Visible = an;
            Anordnen(IsHandleCreated ? Screen.FromControl(this) : Screen.FromPoint(Cursor.Position));
            Invalidate(true); // Windows verschiebt die Karten als Bild, sonst bleiben oben alte Zeilen stehen
        }

        /// <summary>Zeile mit belegtem Knopf und „Ändern“.</summary>
        private void Zuordnung(Card karte, int nr, int y, string titel, string erklaerung, int bw)
        {
            Titel(karte, y, titel, erklaerung);
            int rechts = S(Spalte - 18);
            aendern[nr] = Knopf(karte, L.T("Ändern"), "\uE70F", ButtonKind.Row);
            aendern[nr].Bounds = new Rectangle(rechts - bw, S(y + 6), bw, S(32));
            aendern[nr].AccessibleName = titel + ": " + L.T("Ändern");
            aendern[nr].Click += delegate { warteAuf = warteAuf == nr ? -1 : nr; erstLoslassen = true; Anzeigen(); };
            felder[nr] = new KnopfFeld(k);
            felder[nr].Bounds = new Rectangle(rechts - bw - S(10) - S(128), S(y + 6), S(128), S(32));
            karte.Controls.Add(felder[nr]);
        }

        private Rectangle Rechts(int breite, int y, int hoehe)
        {
            return new Rectangle(S(Spalte - 18 - breite), S(y + (44 - hoehe) / 2f), S(breite), S(hoehe));
        }

        private int BreiteFuer(string text, string zeichen)
        {
            return ButtonStyle.PreferredWidth(text, zeichen, ButtonKind.Row, k, ButtonStyle.RowMinWidth, false);
        }

        private void KopfBauen()
        {
            logo.SizeMode = PictureBoxSizeMode.Zoom;
            logo.Bounds = new Rectangle(S(24), S(20), S(44), S(44));
            using (Icon gross = AppInfo.LoadIcon(S(48)))
                try { logo.Image = Theme.IconToBitmap(gross, S(48)); } catch (Exception ex) { Log.Write("Kopf", ex); }
            Controls.Add(logo);

            const TextFormatFlags eng = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            Label name = new NoPaddingLabel();
            name.Text = AppInfo.Name;
            name.AutoSize = true;
            name.UseMnemonic = false;
            name.Font = Theme.UiFont(22f * k, FontStyle.Bold);
            Size ns = TextRenderer.MeasureText(name.Text, name.Font, Size.Empty, eng);
            name.Location = new Point(S(84), S(18));
            Controls.Add(name);

            Label zweck = new NoPaddingLabel();
            zweck.Text = L.T("Menüs von FlatOut 2 mit dem Controller bedienen");
            zweck.AutoSize = true;
            zweck.Tag = "sub";
            zweck.Font = Theme.UiFont(13.5f * k, FontStyle.Regular);
            zweck.Location = new Point(S(85), S(48));
            Controls.Add(zweck);

            var version = new VersionPill();
            version.Text = "Version " + AppInfo.ShownVersion;
            int vw;
            using (Font f = Theme.UiFont(10.5f * k, FontStyle.Regular))
                vw = TextRenderer.MeasureText(version.Text, f, Size.Empty, eng).Width + S(16);
            int ende = NoPaddingLabel.InkRight(name); // letzter sichtbarer Pixel, 12 Abstand + 1 Rand des Buchstabens
            version.Bounds = new Rectangle(name.Left + (ende > 0 ? ende : ns.Width) + S(13), name.Top + (ns.Height - S(21)) / 2, vw, S(21));
            version.Click += delegate { AboutDialog.ShowFor(this); };
            Controls.Add(version);
        }

        private Card Karte(string titel, int x, int y, int hoehe)
        {
            var c = new Card();
            c.Title = titel;
            c.UiScale = k;
            c.Bounds = new Rectangle(S(x), S(y), S(Spalte), S(y + hoehe) - S(y));
            flaeche.Controls.Add(c);
            return c;
        }

        /// <summary>Zeile mit Titel und grauer Erklärung; liefert die Erklärung.</summary>
        private Label Titel(Card karte, int y, string titel, string erklaerung, int x = 0)
        {
            Label a = new NoPaddingLabel(), b = new NoPaddingLabel();
            a.Text = titel; b.Text = erklaerung;
            a.Font = Theme.UiFont(13.5f * k, FontStyle.Regular);
            b.Font = Theme.UiFont(12f * k, FontStyle.Regular);
            b.Tag = "sub";
            a.Location = new Point(S(x + 19), S(y + 4)); b.Location = new Point(S(x + 19), S(y + 24));
            foreach (Label l in new[] { a, b }) { l.AutoSize = true; l.UseMnemonic = false; karte.Controls.Add(l); }
            return b;
        }

        private void Schalter(Card karte, ToggleSwitch t, int y, bool an, int x = 0)
        {
            t.Checked = an;
            t.Bounds = Rechts(44, y, 22);
            t.Left += S(x);
            karte.Controls.Add(t);
        }

        private static ModernButton Knopf(Control ziel, string text, string zeichen, ButtonKind art)
        {
            var b = new ModernButton();
            b.Text = text; b.Glyph = zeichen; b.Kind = art;
            ziel.Controls.Add(b);
            return b;
        }

        // ------------------------------------------------------------------ Controller

        private static bool Gleich(int[] a, int[] b)
        {
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        private int[] Belegung { get { return istXbox ? neu.Xbox : neu.Andere; } }
        private Zustand gelesen;

        private void Takt()
        {
            gelesen = Demo.Active ? Demo.Controller : leser.Lesen();
            if (gelesen.Verbunden)
            {
                if (bauart != gelesen.Bauart)
                {
                    // erste Einrichtung: passende Belegung für diesen Controller, solange nichts geändert wurde
                    if (!original.Vorhanden && !gelesen.Xbox && Gleich(neu.Andere, Einstellungen.StandardFuer(bauart)))
                        neu.Andere = Einstellungen.StandardFuer(gelesen.Bauart);
                    bauart = gelesen.Bauart;
                }
                if (istXbox != gelesen.Xbox) { istXbox = gelesen.Xbox; warteAuf = -1; BelegungPruefen(); }
            }
            else warteAuf = -1;

            if (warteAuf >= 0)
            {
                if (gelesen.Knoepfe == 0) erstLoslassen = false;
                else if (!erstLoslassen)
                {
                    int nr = 0;
                    while ((gelesen.Knoepfe & 1u << nr) == 0) nr++;
                    Belegung[warteAuf] = nr;
                    warteAuf = -1;
                    BelegungPruefen();
                }
            }
            Anzeigen();
        }

        private void Anzeigen()
        {
            Setze(verbunden, !gelesen.Verbunden ? L.T("Kein Controller gefunden – bitte anschließen")
                : bauart == Bauart.WiePlayStation ? L.T("Controller verbunden (wie PlayStation)") : L.F("{0} verbunden", ControllerLeser.BauartName(bauart)));
            for (int i = 0; i < Einstellungen.AnzahlAktionen; i++)
            {
                int nr = Belegung[i];
                bool wartet = i == warteAuf;
                felder[i].Zeigen(wartet ? new KnopfBild(KnopfForm.Text, L.T("Knopf drücken …")) : ControllerLeser.Bild(bauart, nr),
                    wartet || (nr >= 0 && (gelesen.Knoepfe & 1u << nr) != 0));
                Setze(aendern[i], wartet ? L.T("Abbrechen") : L.T("Ändern"));
                string zeichen = wartet ? null : "\uE70F";
                if (aendern[i].Glyph != zeichen) { aendern[i].Glyph = zeichen; aendern[i].Invalidate(); }
                if (aendern[i].Enabled != gelesen.Verbunden) aendern[i].Enabled = gelesen.Verbunden;
            }
        }

        private static void Setze(Control c, string text) { if (c.Text != text) c.Text = text; }

        /// <summary>Hinweis, wenn sich Knöpfe in die Quere kommen; sonst Statuszeile leeren.</summary>
        private void BelegungPruefen()
        {
            if (status == null) return;
            string hinweis = Hinweis(Belegung, automatik.Checked);
            if (hinweis != null) Melden(hinweis, StatusKind.Warning);
            else if (Einstellungen.LadeFehler != null) Melden(L.T("Einstellungsdatei nicht lesbar, Speichern ist gesperrt."), StatusKind.Warning);
            else Melden("", StatusKind.Info);
        }

        internal static string Hinweis(int[] b, bool automatik)
        {
            int ok = b[(int)Aktion.Bestaetigen], zurueck = b[(int)Aktion.Zurueck], loeschen = b[(int)Aktion.Loeschen], pause = b[(int)Aktion.Pause];
            if (Gleich(ok, zurueck) || Gleich(ok, loeschen) || Gleich(ok, pause) || Gleich(zurueck, loeschen) || Gleich(loeschen, pause))
                return L.T("Zwei Menüfunktionen liegen auf demselben Knopf.");
            if (!automatik) return null;
            // Bestätigen ist erlaubt: Enter stört im Rennen nicht (im Spiel geprüft). Esc öffnet das Pausemenü.
            foreach (int f in new[] { b[(int)Aktion.Gas], b[(int)Aktion.Bremse] })
                if (Gleich(f, zurueck) || Gleich(f, loeschen) || Gleich(f, pause))
                    return L.T("Gas und Bremse nicht auf Zurück, Löschen oder Pause.");
            return null;
        }

        private static bool Gleich(int a, int b) { return a >= 0 && a == b; }

        // ------------------------------------------------------------------ Sprache

        private static string SprachName(string wert)
        {
            return wert == L.AutoSetting ? L.F("Automatisch ({0})", L.AutoLanguage.Name) : L.Resolve(wert).Name;
        }

        private void SpracheAnzeigen()
        {
            sprache.Text = SprachName(neu.Sprache);
            sprache.AccessibleName = L.T("Sprache") + ": " + sprache.Text;
        }

        private void SprachMenue()
        {
            if (sprachMenue != null) sprachMenue.Dispose();
            MenuTheme t = MenuTheme.Current(Theme.IsDark);
            var m = new ContextMenuStrip();
            sprachMenue = m;
            m.Renderer = new ModernRenderer(t, k, 8f * k);
            m.Font = new Font("Segoe UI", 9.5f);
            m.ShowCheckMargin = false;
            m.ShowImageMargin = true;
            if (Environment.OSVersion.Version.Build >= 22000) m.DropShadowEnabled = false;
            m.ImageScalingSize = new Size(S(36), S(16));
            m.Padding = new Padding(0, S(4), 0, S(4));
            m.MinimumSize = new Size(sprache.Width, 0);
            m.Opened += delegate { MenuHelper.RoundCorners(m, 8f * k); };
            var werte = new List<string> { L.AutoSetting };
            foreach (L.Language l in L.Languages) werte.Add(l.Code);
            foreach (string w in werte)
            {
                string wert = w;
                GlyphMenuItem e = TrayMenue.Eintrag(m, t, k, SprachName(wert), '\0', delegate { neu.Sprache = wert; SpracheAnzeigen(); });
                e.Radio = true;
                e.Checked = wert == neu.Sprache;
                m.Items.Add(e);
            }
            m.Items.Add(new MenuSpacer(S(4)));
            MenuHelper.ShowOnScreen(m, sprache, new Point(sprache.Width, sprache.Height + S(4)), ToolStripDropDownDirection.BelowLeft);
        }

        // ------------------------------------------------------------------ Spieldatei und Speichern

        private void SpielWaehlen()
        {
            using (var d = new OpenFileDialog())
            {
                d.Title = L.T("FlatOut2.exe auswählen");
                d.Filter = L.T("Programme (*.exe)") + "|*.exe";
                try { if (Spieldatei.Vorhanden(pfad.Text)) d.InitialDirectory = Path.GetDirectoryName(pfad.Text); } catch (ArgumentException) { }
                if (d.ShowDialog(this) == DialogResult.OK) { pfad.Text = d.FileName; ausgewaehlt = true; }
            }
        }

        private void Auslesen()
        {
            neu.SpielPfad = pfad.Text.Trim().Trim('"');
            neu.StickAlsRichtung = stick.Checked;
            neu.Fahrautomatik = automatik.Checked;
            neu.UpdateCheck = pruefen.Checked;
            neu.AutoInstall = installieren.Checked;
            // ändert das Programm nebenbei, zählt nicht als Änderung auf dieser Seite
            neu.LastUpdateCheck = original.LastUpdateCheck;
            neu.UpdateGefragt = original.UpdateGefragt;
            neu.UpdateAbgelehnt = original.UpdateAbgelehnt;
        }

        private bool Geaendert { get { Auslesen(); return neu.AlsText() != original.AlsText(); } }

        /// <summary>Speichern bestätigt die Spieldatei nur bei der ersten Einrichtung, einem anderen Pfad oder nach „Durchsuchen“.</summary>
        internal static bool BestaetigtSpiel(Einstellungen bisher, string pfad, bool ausgewaehlt)
        {
            return ausgewaehlt || !bisher.Vorhanden || !string.Equals(pfad, bisher.SpielPfad, StringComparison.OrdinalIgnoreCase);
        }

        private void Speichern(bool spielen)
        {
            warteAuf = -1;
            Auslesen();
            string problem = Spieldatei.PfadProblem(neu.SpielPfad);
            if (problem != null) { Melden(problem, StatusKind.Error); pfad.Focus(); return; }
            if (!Spieldatei.Vorhanden(neu.SpielPfad)) { Melden(L.T("Die Spieldatei wurde nicht gefunden."), StatusKind.Error); pfad.Focus(); return; }
            if (!neu.SpielPfad.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)) { Melden(L.T("Die Spieldatei muss eine .exe sein."), StatusKind.Error); pfad.Focus(); return; }
            if (neu.AutoInstall && !original.AutoInstall) neu.UpdateAbgelehnt = ""; // bewusst wieder eingeschaltet
            // Sonst bleibt der bisherige Prüfwert: Wurde die Datei inzwischen ausgetauscht, muss der Start danach fragen
            if (BestaetigtSpiel(original, neu.SpielPfad, ausgewaehlt))
            {
                try { neu.SpielPruefwert = Spieldatei.Pruefwert(neu.SpielPfad); }
                catch (Exception ex) { Log.Write("Spieldatei", ex); Melden(L.F("Spieldatei nicht lesbar: {0}", ex.Message), StatusKind.Error); return; }
            }
            // Datei nicht lesbar und „Ohne Speichern weiter“: vor dem Start trotzdem mit diesen Werten spielen
            string fehler = spielen && Einstellungen.LadeFehler != null ? null : neu.Speichern();
            if (fehler != null) { Melden(L.F("Nicht gespeichert: {0}", fehler), StatusKind.Error); return; }
            bool andereSprache = neu.Sprache != original.Sprache;
            original.Uebernehmen(neu);
            ausgewaehlt = false;
            if (andereSprache) L.Set(original.Sprache);
            if (spielen) { Spielen = true; OhneRueckfrageSchliessen(); return; }
            gespeichert = true;
            abbrechen.Text = L.T("Schließen");
            Melden(L.T("Gespeichert"), StatusKind.Success);
            if (andereSprache && SpracheGeaendert != null) SpracheGeaendert(this, EventArgs.Empty);
            if (NachSpeichern != null) NachSpeichern(this, EventArgs.Empty);
        }

        public void Melden(string text, StatusKind art)
        {
            statusZeit.Stop();
            status.SetMessage(text, art);
            status.Visible = text.Length > 0;
            if (art == StatusKind.Success) statusZeit.Start(); // nach 5 s wieder der Stand davor
        }

        public void OhneRueckfrageSchliessen()
        {
            verwerfen = true;
            Close();
        }

        private void Abbrechen() { if (gespeichert) Close(); else OhneRueckfrageSchliessen(); }

        /// <summary>Keine ungespeicherten Änderungen oder der Benutzer verwirft sie.</summary>
        public bool DarfVerwerfen()
        {
            return !Geaendert || MessageBox.Show(this, L.T("Die Änderungen sind noch nicht gespeichert.\n\nÄnderungen verwerfen?"), AppInfo.Name,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes;
        }

        protected override void OnFormClosing(FormClosingEventArgs e)
        {
            if (e.CloseReason == CloseReason.UserClosing && !verwerfen && !Demo.Active) e.Cancel = !DarfVerwerfen();
            base.OnFormClosing(e);
        }

        // ------------------------------------------------------------------ Fenster

        private void FarbenGeaendert(object s, UserPreferenceChangedEventArgs e)
        {
            if (!IsDisposed && IsHandleCreated) BeginInvoke((MethodInvoker)Farben);
        }

        private void Farben()
        {
            Palette p = Theme.Current;
            if (!Demo.Active) Theme.Accent = Theme.SystemAccent;
            BackColor = p.Back; ForeColor = p.Text;
            Faerben(this, p);
            if (IsHandleCreated) NativeMethods.UseDarkTitleBar(Handle, p.Dark);
        }

        private static void Faerben(Control c, Palette p)
        {
            foreach (Control x in c.Controls)
            {
                if (!(x is Card)) x.BackColor = c is Card ? p.Card : p.Back;
                if (x is Label) x.ForeColor = (x.Tag as string) == "sub" ? p.SubText : p.Text;
                if (x is Panel) Faerben(x, p); // auch Card
                x.Invalidate(true);
            }
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            NativeMethods.UseDarkTitleBar(Handle, Theme.IsDark);
        }

        protected override void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            Rectangle r = Screen.FromPoint(Cursor.Position).WorkingArea;
            Location = new Point(r.Left + Math.Max(0, (r.Width - Width) / 2), r.Top + Math.Max(0, (r.Height - Height) / 2));
            MinimumSize = Size;
            MaximumSize = Size;
        }

        protected override void OnShown(EventArgs e)
        {
            base.OnShown(e);
            speichern.Focus();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Escape)
            {
                if (warteAuf >= 0) { warteAuf = -1; Anzeigen(); } else Abbrechen();
                e.Handled = true;
            }
            else if (e.KeyCode == Keys.Enter && e.Modifiers == Keys.None && !(ActiveControl is ModernButton) && !(ActiveControl is VersionPill))
            {
                Speichern(vorStart); // wie der Hauptknopf
                e.Handled = e.SuppressKeyPress = true;
            }
            base.OnKeyDown(e);
        }

        private const int WM_NCHITTEST = 0x0084, HTCLIENT = 1, HTLEFT = 10, HTBOTTOMRIGHT = 17;

        protected override void WndProc(ref Message m)
        {
            base.WndProc(ref m);
            if (m.Msg != WM_NCHITTEST) return;
            int hit = m.Result.ToInt32();
            if (hit >= HTLEFT && hit <= HTBOTTOMRIGHT) m.Result = (IntPtr)HTCLIENT; // feste Größe: keine Pfeile am Rand
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                SystemEvents.UserPreferenceChanged -= FarbenGeaendert;
                Updater.AvailableChanged -= UpdateGefunden;
                takt.Dispose();
                statusZeit.Dispose();
                tipps.Dispose();
                if (sprachMenue != null) sprachMenue.Dispose();
                if (logo.Image != null) logo.Image.Dispose();
            }
            base.Dispose(disposing);
        }
    }

    /// <summary>Zeigt den belegten Knopf; gedrückt oder beim Zuweisen in Akzentfarbe hervorgehoben.</summary>
    internal sealed class KnopfFeld : Control
    {
        private readonly float k;
        private bool hervor;
        private KnopfBild bild;

        public KnopfFeld(float skalierung)
        {
            k = skalierung;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
            SetStyle(ControlStyles.Selectable, false);
            TabStop = false;
        }

        public void Zeigen(KnopfBild neu, bool hervorheben)
        {
            if (neu.Text == Text && hervorheben == hervor && neu.Form == bild.Form && neu.Farbe == bild.Farbe) return;
            Text = neu.Text;
            bild = neu;
            hervor = hervorheben;
            Invalidate();
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color fuellung = hervor ? Theme.Blend(p.Card, Theme.Accent, p.Dark ? 0.30f : 0.14f) : Theme.Blend(p.Card, p.Text, 0.05f);
            using (GraphicsPath r = Theme.RoundRect(new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f), 4 * k))
            {
                using (var b = new SolidBrush(fuellung)) g.FillPath(b, r);
                if (hervor) using (var stift = new Pen(Theme.Accent)) g.DrawPath(stift, r);
            }
            Color farbe = !hervor ? p.Text : p.Dark ? Theme.Blend(Theme.Accent, Color.White, 0.6f) : Theme.Blend(Theme.Accent, Color.Black, 0.25f);
            using (Font f = Theme.UiFont(13.5f * k, FontStyle.Regular))
            {
                const TextFormatFlags art = TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
                if (bild.Form == KnopfForm.Text)
                {
                    TextRenderer.DrawText(g, Text, f, new Rectangle(0, 0, Width, Height), farbe, art | TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis);
                    return;
                }
                bool nameInnen = bild.Form == KnopfForm.Buchstabe || bild.Form == KnopfForm.Schulter || bild.Form == KnopfForm.Stick;
                float h = bild.Form == KnopfForm.Stick ? 22 * k : 18 * k, b = bild.Form == KnopfForm.Schulter ? 34 * k : h, abstand = 8 * k;
                int tw = nameInnen ? 0 : TextRenderer.MeasureText(g, Text, f, Size.Empty, art).Width;
                float x = (Width - b - (nameInnen ? 0 : abstand + tw)) / 2f;
                SymbolZeichnen(g, new RectangleF(x, (Height - h) / 2f, b, h), p, fuellung);
                if (!nameInnen) TextRenderer.DrawText(g, Text, f, new Rectangle((int)Math.Round(x + b + abstand), 0, tw + 2, Height), farbe, art);
            }
        }

        private void SymbolZeichnen(Graphics g, RectangleF r, Palette p, Color hinten)
        {
            Color neutral = Theme.Blend(p.Card, p.Text, 0.72f);
            if (bild.Form == KnopfForm.Buchstabe || bild.Form == KnopfForm.Schulter)
            {
                Color flaeche = bild.Farbe.IsEmpty ? neutral : bild.Farbe;
                using (var b = new SolidBrush(flaeche))
                    if (bild.Form == KnopfForm.Buchstabe) g.FillEllipse(b, r);
                    else using (GraphicsPath s = Schulter(r)) g.FillPath(b, s);
                Beschriften(g, r, bild.Farbe.IsEmpty ? p.Card : Color.White);
                return;
            }
            if (bild.Form == KnopfForm.Stick)
            {
                using (var stift = new Pen(neutral, 1.6f * k)) g.DrawEllipse(stift, RectangleF.Inflate(r, -k, -k));
                Beschriften(g, r, neutral);
                return;
            }
            Color farbe = bild.Form == KnopfForm.Kreuz ? Color.FromArgb(64, 110, 196) : bild.Form == KnopfForm.Kreis ? Color.FromArgb(208, 52, 62)
                : bild.Form == KnopfForm.Quadrat ? Color.FromArgb(190, 82, 150) : bild.Form == KnopfForm.Dreieck ? Color.FromArgb(18, 140, 112) : neutral;
            if (p.Dark && farbe != neutral) farbe = Theme.Blend(farbe, Color.White, 0.35f);
            r.Inflate(-2.5f * k, -2.5f * k);
            using (var stift = new Pen(farbe, (farbe == neutral ? 1.6f : 2f) * k))
            {
                stift.LineJoin = LineJoin.Round;
                stift.StartCap = stift.EndCap = LineCap.Round;
                switch (bild.Form)
                {
                    case KnopfForm.Kreuz:
                        g.DrawLine(stift, r.Left, r.Top, r.Right, r.Bottom);
                        g.DrawLine(stift, r.Left, r.Bottom, r.Right, r.Top);
                        break;
                    case KnopfForm.Kreis: g.DrawEllipse(stift, r); break;
                    case KnopfForm.Quadrat: g.DrawRectangle(stift, r.X, r.Y, r.Width, r.Height); break;
                    case KnopfForm.Dreieck:
                        g.DrawPolygon(stift, new[] { new PointF(r.Left + r.Width / 2, r.Top), new PointF(r.Right, r.Bottom - k), new PointF(r.Left, r.Bottom - k) });
                        break;
                    case KnopfForm.Linien:
                        for (int i = 0; i < 3; i++)
                        {
                            float y = r.Top + r.Height / 2 + (i - 1) * 4.5f * k;
                            g.DrawLine(stift, r.Left, y, r.Right, y);
                        }
                        break;
                    case KnopfForm.Fenster: // zwei versetzte Rechtecke
                        float w = r.Width * 0.66f, h = r.Height * 0.62f;
                        g.DrawRectangle(stift, r.Left, r.Top, w, h);
                        using (var b = new SolidBrush(hinten)) g.FillRectangle(b, r.Right - w, r.Bottom - h, w, h);
                        g.DrawRectangle(stift, r.Right - w, r.Bottom - h, w, h);
                        break;
                }
            }
        }

        private void Beschriften(Graphics g, RectangleF r, Color farbe)
        {
            using (Font f = Theme.UiFont((bild.Form == KnopfForm.Stick ? 9.5f : 12f) * k, FontStyle.Bold))
                TextRenderer.DrawText(g, Text, f, Rectangle.Round(r), farbe, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                    TextFormatFlags.SingleLine | TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix);
        }

        /// <summary>Schultertaste: oben stark, unten leicht gerundet.</summary>
        private GraphicsPath Schulter(RectangleF r)
        {
            float o = 14 * k, u = 6 * k;
            var s = new GraphicsPath();
            s.AddArc(r.Left, r.Top, o, o, 180, 90);
            s.AddArc(r.Right - o, r.Top, o, o, 270, 90);
            s.AddArc(r.Right - u, r.Bottom - u, u, u, 0, 90);
            s.AddArc(r.Left, r.Bottom - u, u, u, 90, 90);
            s.CloseFigure();
            return s;
        }
    }
}