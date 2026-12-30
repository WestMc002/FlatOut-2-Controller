// FlatOut 2 Controller – Menüs von FlatOut 2 mit dem Controller bedienen
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Forms;

namespace FlatOut2Controller
{
    /// <summary>
    /// Bilder für die README mit Beispieldaten: "FlatOut 2 Controller.exe" --screenshots [Zielordner]. Eigene Einstellungen
    /// bleiben unberührt, es wird kein Controller gelesen und kein Spiel gestartet. Aufnahmetechnik aus WindowGrid: jedes
    /// Bild einmal vor Schwarz und einmal vor Weiß, daraus ergeben sich runde Ecken und Schatten.
    /// </summary>
    internal static class Demo
    {
        /// <summary>true, solange die Bilder entstehen.</summary>
        public static bool Active;

        /// <summary>Programmordner im Info-Fenster (statt des echten Pfads).</summary>
        public const string ProgramPath = @"C:\Tools\FlatOut 2 Controller";

        /// <summary>Beispiel: Xbox-Controller, A gedrückt.</summary>
        public static Zustand Controller
        {
            get
            {
                var z = new Zustand();
                z.Verbunden = z.Xbox = true;
                z.Knoepfe = 1;
                return z;
            }
        }

        internal static Einstellungen Beispiel()
        {
            var e = new Einstellungen();
            e.SpielPfad = @"C:\Spiele\FlatOut2\FlatOut2.exe";
            e.Vorhanden = true;
            return e;
        }

        internal static void Kopf(MenuHeader kopf)
        {
            kopf.StatusColor = MenuHeader.StatusActive;
            kopf.Status = L.F("Aktiv · {0}", ControllerLeser.BauartName(Bauart.Xbox));
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct RECT { public int Left, Top, Right, Bottom; }

        [DllImport("dwmapi.dll")]
        private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attr, out RECT value, int size);

        private const int DWMWA_EXTENDED_FRAME_BOUNDS = 9;

        public static bool RunScreenshots(string outDir)
        {
            try
            {
                Active = true;
                Theme.Accent = Color.FromArgb(0, 120, 212);
                Directory.CreateDirectory(outDir);
                Rectangle area = Screen.PrimaryScreen.WorkingArea;
                Cursor.Position = new Point(area.Right - 2, area.Bottom - 2); // Maus aus dem Bild
                MethodInvoker nichts = delegate { };
                using (Backdrop backdrop = new Backdrop())
                {
                    // Hintergrundfläche einmal vorab anzeigen: das erste Anzeigen schließt sonst ein offenes Menü
                    backdrop.Cover(new Rectangle(area.Right - 2, area.Bottom - 2, 1, 1), Color.Black, IntPtr.Zero);
                    Pump(300);
                    backdrop.Hide();
                    foreach (bool dark in new[] { false, true })
                    {
                        Theme.Override = dark;
                        string suffix = dark ? "dunkel" : "hell";
                        Shot(backdrop, delegate { return new Einrichtung(Beispiel(), true); }, Path.Combine(outDir, suffix + ".png"));
                        using (var menu = new ContextMenuStrip())
                        {
                            TrayMenue.Aufbauen(menu, Kopf, nichts, null, nichts, nichts);
                            menu.Opened += delegate { MenuHelper.RoundCorners(menu); };
                            IntPtr h = menu.Handle;
                            GC.KeepAlive(h);
                            Size size = menu.GetPreferredSize(Size.Empty);
                            menu.AutoClose = false; // sonst schließt die Hintergrundfläche das Menü mitten in der Aufnahme
                            menu.Show(new Point(area.Left + (area.Width - size.Width) / 2, area.Top + Math.Max(0, (area.Height - size.Height) / 2)));
                            Pump(800);
                            Save(Capture(backdrop, menu.Handle, menu.Bounds, Margin(menu)), Path.Combine(outDir, "menue-" + suffix + ".png"));
                            menu.AutoClose = true;
                            menu.Close();
                            Pump(200);
                        }
                        Shot(backdrop, delegate { return new AboutDialog(null); }, Path.Combine(outDir, "info-" + suffix + ".png"));
                    }
                }
                return true;
            }
            catch (Exception ex)
            {
                WriteErrorLog(outDir, ex.ToString());
                return false;
            }
            finally
            {
                Theme.Override = null;
                Active = false;
            }
        }

        /// <summary>
        /// Fehlerprotokoll je Lauf neu anlegen („Fehler-&lt;Datum&gt;-&lt;Uhrzeit&gt;.txt“). Vorhandene Dateien bleiben immer
        /// erhalten, denn der Zielordner ist frei wählbar.
        /// </summary>
        private static void WriteErrorLog(string outDir, string text)
        {
            string name = "Fehler-" + DateTime.Now.ToString("yyyyMMdd-HHmmss", System.Globalization.CultureInfo.InvariantCulture);
            for (int i = 1; i <= 20; i++)
            {
                string file = Path.Combine(outDir, name + (i > 1 ? "-" + i : "") + ".txt");
                try
                {
                    using (FileStream fs = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
                    {
                        byte[] data = new System.Text.UTF8Encoding(true).GetBytes(text);
                        fs.Write(data, 0, data.Length);
                    }
                    return;
                }
                catch (IOException) { if (!File.Exists(file)) return; } // Name schon vergeben: nächsten nehmen
                catch { return; }
            }
        }

        // ------------------------------------------------------------------ Fenster und Menü aufnehmen

        private static void Shot(Backdrop backdrop, Func<Form> create, string file)
        {
            using (Form f = create())
            {
                f.ShowInTaskbar = false;
                f.StartPosition = FormStartPosition.CenterScreen;
                f.Show();
                f.TopMost = true;
                f.Activate();
                Pump(1500); // Aufbau und Zeichnen abwarten
                RECT r;
                Rectangle bounds = DwmGetWindowAttribute(f.Handle, DWMWA_EXTENDED_FRAME_BOUNDS, out r, Marshal.SizeOf(typeof(RECT))) == 0
                    ? Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom)
                    : f.Bounds;
                Save(Capture(backdrop, f.Handle, bounds, Margin(f)), file);
                f.Close();
            }
            Pump(300);
        }

        /// <summary>Rand um das Fenster für den Schatten (24 Einheiten).</summary>
        private static int Margin(Control c)
        {
            try { using (Graphics g = c.CreateGraphics()) return (int)Math.Round(24 * g.DpiX / 96f); }
            catch { return 24; }
        }

        /// <summary>Nimmt den Bereich vor schwarzem und vor weißem Hintergrund auf und berechnet daraus die Durchsichtigkeit.</summary>
        private static Bitmap Capture(Backdrop backdrop, IntPtr target, Rectangle bounds, int margin)
        {
            Rectangle r = Rectangle.Inflate(bounds, margin, margin);
            backdrop.Cover(r, Color.Black, target);
            Pump(300);
            using (Bitmap onBlack = Grab(r))
            {
                backdrop.Cover(r, Color.White, target);
                Pump(300);
                using (Bitmap onWhite = Grab(r))
                {
                    backdrop.Hide();
                    return Combine(onBlack, onWhite);
                }
            }
        }

        private static Bitmap Grab(Rectangle r)
        {
            Bitmap bmp = new Bitmap(r.Width, r.Height, PixelFormat.Format32bppArgb);
            using (Graphics g = Graphics.FromImage(bmp)) g.CopyFromScreen(r.Location, Point.Empty, r.Size);
            return bmp;
        }

        private static Bitmap Combine(Bitmap onBlack, Bitmap onWhite)
        {
            int w = onBlack.Width, h = onBlack.Height;
            Rectangle rect = new Rectangle(0, 0, w, h);
            Bitmap result = new Bitmap(w, h, PixelFormat.Format32bppArgb);
            BitmapData bd = onBlack.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            BitmapData wd = onWhite.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            BitmapData od = result.LockBits(rect, ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
            try
            {
                int n = bd.Stride * h;
                byte[] b = new byte[n];
                byte[] wh = new byte[n];
                byte[] o = new byte[n];
                Marshal.Copy(bd.Scan0, b, 0, n);
                Marshal.Copy(wd.Scan0, wh, 0, n);
                for (int i = 0; i + 3 < n; i += 4)
                {
                    int diff = ((wh[i] - b[i]) + (wh[i + 1] - b[i + 1]) + (wh[i + 2] - b[i + 2])) / 3;
                    int a = Math.Max(0, Math.Min(255, 255 - diff));
                    if (a == 0) continue; // ganz durchsichtig
                    for (int c = 0; c < 3; c++) o[i + c] = (byte)Math.Min(255, b[i + c] * 255 / a);
                    o[i + 3] = (byte)a;
                }
                Marshal.Copy(o, 0, od.Scan0, n);
            }
            finally
            {
                onBlack.UnlockBits(bd);
                onWhite.UnlockBits(wd);
                result.UnlockBits(od);
            }
            return result;
        }

        private static void Save(Bitmap bmp, string file)
        {
            using (bmp) bmp.Save(file, ImageFormat.Png);
        }

        /// <summary>Wartet und verarbeitet dabei die Fensternachrichten (Zeichnen, Laden).</summary>
        private static void Pump(int ms)
        {
            Stopwatch sw = Stopwatch.StartNew();
            while (sw.ElapsedMilliseconds < ms)
            {
                Application.DoEvents();
                Thread.Sleep(10);
            }
        }

        /// <summary>Einfarbige Fläche hinter dem aufgenommenen Bereich.</summary>
        private sealed class Backdrop : Form
        {
            public Backdrop()
            {
                FormBorderStyle = FormBorderStyle.None;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.Manual;
                TopMost = true;
            }

            protected override bool ShowWithoutActivation { get { return true; } }

            protected override CreateParams CreateParams
            {
                get
                {
                    CreateParams cp = base.CreateParams;
                    cp.ExStyle |= 0x08000000 | 0x00000080; // WS_EX_NOACTIVATE, WS_EX_TOOLWINDOW
                    return cp;
                }
            }

            public void Cover(Rectangle r, Color color, IntPtr target)
            {
                BackColor = color;
                Bounds = r;
                if (!Visible) Show();
                // vor alle anderen Fenster legen, danach das aufgenommene Fenster bzw. Menü wieder davor
                SetWindowPos(Handle, HwndTopmost, 0, 0, 0, 0, NoMoveSizeActivate);
                if (target != IntPtr.Zero) SetWindowPos(target, HwndTopmost, 0, 0, 0, 0, NoMoveSizeActivate);
                Refresh();
            }

            private static readonly IntPtr HwndTopmost = new IntPtr(-1);
            private const uint NoMoveSizeActivate = 0x0001 | 0x0002 | 0x0010; // SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE

            [DllImport("user32.dll")]
            private static extern bool SetWindowPos(IntPtr hWnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        }
    }
}