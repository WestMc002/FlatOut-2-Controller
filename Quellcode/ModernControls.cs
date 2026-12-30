// FlatOut 2 Controller – Menüs von FlatOut 2 mit dem Controller bedienen
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.IO;
using System.Windows.Forms;

namespace FlatOut2Controller
{
    /// <summary>Basis für selbst gezeichnete Steuerelemente.</summary>
    internal abstract class ModernControl : Control
    {
        protected bool Hover;
        protected bool Pressed;

        protected ModernControl()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            SetStyle(ControlStyles.StandardDoubleClick, false);
            Cursor = Cursors.Hand;
        }

        protected float UiFactor
        {
            get { return Height / (float)BaseHeight; }
        }

        protected abstract int BaseHeight { get; }

        protected Graphics Prepare(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            return g;
        }

        protected override void OnMouseEnter(EventArgs e) { Hover = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { Hover = false; Pressed = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { if (e.Button == MouseButtons.Left) { Pressed = true; Invalidate(); } base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { Pressed = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnEnabledChanged(EventArgs e) { Invalidate(); base.OnEnabledChanged(e); }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    }

    /// <summary>Ein-/Aus-Schalter im Windows-11-Stil.</summary>
    internal sealed class ToggleSwitch : ModernControl
    {
        private bool _checked;
        private float _pos;
        private readonly Timer _anim;
        public event EventHandler CheckedChanged;

        public ToggleSwitch()
        {
            _anim = new Timer();
            _anim.Interval = 12;
            _anim.Tick += delegate
            {
                float target = _checked ? 1f : 0f;
                _pos += (target - _pos) * 0.35f;
                if (Math.Abs(target - _pos) < 0.02f) { _pos = target; _anim.Stop(); }
                Invalidate();
            };
            TabStop = true;
        }

        protected override int BaseHeight { get { return 22; } }

        [DefaultValue(false)]
        public bool Checked
        {
            get { return _checked; }
            set
            {
                if (_checked == value) return;
                _checked = value;
                if (IsHandleCreated && Visible) _anim.Start();
                else _pos = value ? 1f : 0f;
                Invalidate();
                if (CheckedChanged != null) CheckedChanged(this, EventArgs.Empty);
            }
        }

        protected override void OnClick(EventArgs e)
        {
            Focus();
            Checked = !Checked;
            base.OnClick(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { Checked = !Checked; e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Prepare(e);
            Palette p = Theme.Current;
            float sc = UiFactor;
            RectangleF track = new RectangleF(1f * sc, 1f * sc, Width - 2f * sc - 1, Height - 2f * sc - 1);
            float r = track.Height / 2f;
            Color accent = Enabled ? Theme.Accent : p.ToggleOff;

            using (GraphicsPath path = Theme.RoundRect(track, r))
            {
                Color offFill = Hover ? p.Hover : p.Input;
                Color fill = Theme.Blend(offFill, accent, _pos);
                using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, path);
                if (_pos < 0.99f)
                {
                    using (Pen pen = new Pen(Theme.WithAlpha(p.ToggleOff, (int)(255 * (1 - _pos))), Math.Max(1f, sc)))
                        g.DrawPath(pen, path);
                }
            }

            float knobOff = track.Height * 0.5f;
            float knobOn = track.Height * 0.64f;
            if (Pressed) { knobOff *= 1.1f; knobOn *= 1.05f; }
            float knob = knobOff + (knobOn - knobOff) * _pos;
            float minX = track.X + track.Height / 2f;
            float maxX = track.Right - track.Height / 2f;
            float cx = minX + (maxX - minX) * _pos;
            float cy = track.Y + track.Height / 2f;
            Color knobColor = Theme.Blend(p.ToggleOff, Theme.ContrastText(accent), _pos);
            using (SolidBrush b = new SolidBrush(knobColor))
                g.FillEllipse(b, cx - knob / 2f, cy - knob / 2f, knob, knob);

            if (Focused && ShowFocusCues)
            {
                using (GraphicsPath path = Theme.RoundRect(RectangleF.Inflate(track, -0.5f, -0.5f), r))
                using (Pen pen = new Pen(Theme.WithAlpha(p.Text, 90), 1f) { DashStyle = DashStyle.Dot })
                    g.DrawPath(pen, path);
            }
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _anim.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>Textfeld im Stil der übrigen Eingaben: abgerundeter Rahmen, Innenabstand, Akzent bei Fokus.</summary>
    internal sealed class TextField : ModernControl
    {
        private readonly TextBox _box;

        public TextField()
        {
            Cursor = Cursors.IBeam;
            _box = new TextBox();
            _box.BorderStyle = BorderStyle.None;
            _box.GotFocus += delegate { Invalidate(); };
            _box.LostFocus += delegate { Invalidate(); };
            Controls.Add(_box);
        }

        protected override int BaseHeight { get { return 32; } }

        public override string Text
        {
            get { return _box.Text; }
            set { _box.Text = value; }
        }

        public int MaxLength
        {
            get { return _box.MaxLength; }
            set { _box.MaxLength = value; }
        }

        public override Font Font
        {
            get { return base.Font; }
            set { base.Font = value; _box.Font = value; LayoutBox(); }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            LayoutBox();
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            _box.Focus();
        }

        protected override void OnGotFocus(EventArgs e)
        {
            base.OnGotFocus(e);
            _box.Focus();
        }

        private void LayoutBox()
        {
            int padX = (int)Math.Round(10f * UiFactor);
            int h = _box.PreferredHeight;
            _box.Bounds = new Rectangle(padX, Math.Max(1, (Height - h) / 2), Math.Max(10, Width - padX * 2), h);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Prepare(e);
            Palette p = Theme.Current;
            float sc = UiFactor;
            if (_box.BackColor != p.Input) _box.BackColor = p.Input;
            if (_box.ForeColor != p.Text) _box.ForeColor = p.Text;
            bool focus = _box.Focused;
            RectangleF box = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath path = Theme.RoundRect(box, 5f * sc))
            {
                using (SolidBrush b = new SolidBrush(p.Input)) g.FillPath(b, path);
                using (Pen pen = new Pen(focus ? Theme.Accent : p.InputBorder, focus ? 1.5f * sc : 1f)) g.DrawPath(pen, path);
            }
        }
    }

    /// <summary>Flache Schaltfläche, optional in Akzentfarbe.</summary>
    /// <summary>Knopfarten nach „Einstellungsseiten › Knopfgröße und Aussehen“.</summary>
    internal enum ButtonKind
    {
        /// <summary>Knopfpaar unter Karten und in Dialogen, Rückfragen: 120 × 36, 10,5 pt halbfett, 16 Rand.</summary>
        Footer,
        /// <summary>Knopf in einer Kartenzeile, Hinweisleiste, Info-Fenster: 32 hoch, mindestens 96, 12 Rand, 10 pt.</summary>
        Row,
        /// <summary>Symbolknopf ohne Text (Tooltip mit dem Namen): quadratisch, Symbol 16 × 16 in der Mitte.</summary>
        Icon
    }

    /// <summary>
    /// Zeichnen und Maße der Knöpfe (Regel „Knopfgröße und Aussehen“ vom 21.12.2026, Referenz Monitor Dimmer 2.108 und
    /// RDP Pilot 1.81): Ecken 4, Segoe UI Variable Text halbfett, Primärknopf in der Akzentfarbe mit weißem Text,
    /// Sekundärknopf weiß (dunkel: Kartenfarbe) mit dünnem Rand; Symbol aus Segoe Fluent Icons 12 pt in einem Feld
    /// 16 × 16, senkrecht genau auf der Knopfmitte, 8 Abstand zum Text, Symbol und Text zusammen waagerecht mittig.
    /// </summary>
    internal static class ButtonStyle
    {
        public const int FooterHeight = 36, RowHeight = 32, FooterMinWidth = 120, RowMinWidth = 96;

        public static float FontPixels(ButtonKind kind)
        {
            return kind == ButtonKind.Row ? 13.33f : 14f; // 10 pt bzw. 10,5 pt
        }

        public static Font TextFont(ButtonKind kind, float sc)
        {
            return Theme.UiFont(FontPixels(kind) * sc, FontStyle.Bold); // Bold = halbfett (Semibold), siehe Theme.UiFont
        }

        /// <summary>Breite nach Text: Rand je Seite (Footer 16, Row 12), Symbol 16 + 8, mindestens minWidth (bei 100 %).</summary>
        public static int PreferredWidth(string text, string glyph, ButtonKind kind, float sc, int minWidth, bool dropDown)
        {
            if (kind == ButtonKind.Icon) return (int)Math.Round(RowHeight * sc);
            float pad = kind == ButtonKind.Row ? 12f : 16f;
            int tw = 0;
            if (!string.IsNullOrEmpty(text))
                using (Font f = TextFont(kind, sc))
                    tw = TextRenderer.MeasureText(text, f, Size.Empty, TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width;
            float w = tw + 2 * pad * sc;
            if (!string.IsNullOrEmpty(glyph)) w += (16f + (tw > 0 ? 8f : 0f)) * sc;
            if (dropDown) w += 22f * sc;
            return Math.Max((int)Math.Round(minWidth * sc), (int)Math.Ceiling(w));
        }

        public static void Paint(Graphics g, Size size, string text, string glyph, ButtonKind kind, float sc, bool primary,
                                 bool enabled, bool hover, bool pressed, bool focusRing, bool dropDown, bool danger, Palette p)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            RectangleF r = new RectangleF(0.5f, 0.5f, size.Width - 1.5f, size.Height - 1.5f);
            Color fill, border, fore;
            if (primary)
            {
                Color baseColor = danger ? Color.FromArgb(196, 43, 28) : Theme.Accent;
                fill = !enabled ? Theme.Blend(p.Back, baseColor, 0.45f)
                     : pressed ? Theme.Blend(baseColor, p.Dark ? Color.Black : Color.White, 0.18f)
                     : hover ? Theme.Blend(baseColor, p.Dark ? Color.White : Color.Black, 0.10f)
                     : baseColor;
                border = fill;
                fore = Color.White;
            }
            else
            {
                Color card = p.Dark ? p.Card : Color.White;
                fill = !enabled ? card
                     : pressed ? Theme.Blend(card, p.Dark ? Color.White : Color.Black, 0.08f)
                     : hover ? Theme.Blend(card, p.Dark ? Color.White : Color.Black, 0.04f)
                     : card;
                border = p.InputBorder;
                fore = !enabled ? p.SubText : danger ? (p.Dark ? Color.FromArgb(255, 153, 164) : Color.FromArgb(196, 43, 28)) : p.Text;
            }
            using (GraphicsPath path = Theme.RoundRect(r, 4f * sc))
            {
                using (SolidBrush b = new SolidBrush(fill)) g.FillPath(b, path);
                using (Pen pen = new Pen(focusRing ? p.Text : border, 1f)) g.DrawPath(pen, path);
            }

            const TextFormatFlags one = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;
            int gs = (int)Math.Round(16f * sc);
            bool hasGlyph = !string.IsNullOrEmpty(glyph);
            using (Font gf = new Font(Theme.IconFontName, 16f * sc, FontStyle.Regular, GraphicsUnit.Pixel)) // 12 pt
            using (Font f = TextFont(kind, sc))
            {
                if (dropDown)
                {
                    // Auswahlknopf: Text links, kleiner Pfeil rechts
                    int pad = (int)Math.Round(12f * sc);
                    TextRenderer.DrawText(g, text ?? "", f, new Rectangle(pad, 0, Math.Max(0, size.Width - pad - (int)Math.Round(30f * sc)), size.Height), fore,
                        one | TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
                    float x = size.Width - 14f * sc, y = size.Height / 2f;
                    using (Pen pen = new Pen(fore, 1.5f * sc) { StartCap = LineCap.Round, EndCap = LineCap.Round, LineJoin = LineJoin.Round })
                        g.DrawLines(pen, new[] { new PointF(x - 4f * sc, y - 2f * sc), new PointF(x, y + 2f * sc), new PointF(x + 4f * sc, y - 2f * sc) });
                    return;
                }
                int tw = string.IsNullOrEmpty(text) ? 0 : TextRenderer.MeasureText(g, text, f, Size.Empty, one).Width;
                int gap = hasGlyph && tw > 0 ? (int)Math.Round(8f * sc) : 0;
                int total = (hasGlyph ? gs : 0) + gap + tw;
                int x0 = (size.Width - total) / 2;
                if (hasGlyph)
                {
                    Rectangle gr = new Rectangle(x0, (size.Height - gs) / 2, gs, gs); // Feld 16 × 16 auf der Knopfmitte
                    TextRenderer.DrawText(g, glyph, gf, gr, fore, one | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                }
                if (tw > 0)
                {
                    int tx = x0 + (hasGlyph ? gs : 0) + gap;
                    TextRenderer.DrawText(g, text, f, new Rectangle(tx, 0, Math.Min(tw + 2, Math.Max(0, size.Width - tx)), size.Height), fore,
                        one | TextFormatFlags.VerticalCenter | TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
                }
            }
        }
    }

    internal sealed class ModernButton : ModernControl
    {
        public bool Primary { get; set; }
        public bool HasDropDown { get; set; }
        /// <summary>Gefährliche Aktion (z. B. Löschen in einer Rückfrage): rot.</summary>
        public bool Danger { get; set; }

        /// <summary>Knopfart (Größe, Schrift, Rand); Standard: Knopfpaar unter Karten (120 × 36).</summary>
        public ButtonKind Kind { get; set; }

        /// <summary>Optionales Symbol aus "Segoe Fluent Icons" (z. B. "\uE74E" Speichern), links vom Text bzw. allein.</summary>
        public string Glyph { get; set; }

        public ModernButton() { TabStop = true; Kind = ButtonKind.Footer; }

        protected override int BaseHeight
        {
            get
            {
                return Kind == ButtonKind.Footer ? ButtonStyle.FooterHeight : ButtonStyle.RowHeight;
            }
        }

        /// <summary>Skalierung, falls die Höhe von der Regelhöhe abweicht (z. B. Symbolknopf in Feldhöhe); sonst 0.</summary>
        public float UiScale { get; set; }

        private float Sc { get { return UiScale > 0 ? UiScale : UiFactor; } }

        /// <summary>Breite nach Text und Symbol, mindestens 120 (Footer) bzw. 96 (Row) bei 100 %.</summary>
        public int PreferredWidth(float scale)
        {
            int min = Kind == ButtonKind.Row ? ButtonStyle.RowMinWidth : ButtonStyle.FooterMinWidth;
            return ButtonStyle.PreferredWidth(Text, Glyph, Kind, scale, min, HasDropDown);
        }

        /// <summary>Knopfpaar gleich breit: die breiteste bevorzugte Breite für alle (mindestens 120).</summary>
        public static int SameWidth(float scale, params ModernButton[] buttons)
        {
            int w = 0;
            foreach (ModernButton b in buttons) w = Math.Max(w, b.PreferredWidth(scale));
            foreach (ModernButton b in buttons) b.Width = w;
            return w;
        }

        protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
        {
            if (HasDropDown && (keyData == (Keys.Alt | Keys.Down) || keyData == Keys.F4))
            {
                OnClick(EventArgs.Empty);
                return true;
            }
            return base.ProcessCmdKey(ref msg, keyData);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { OnClick(EventArgs.Empty); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Prepare(e);
            ButtonStyle.Paint(g, Size, Kind == ButtonKind.Icon ? null : Text, Glyph, Kind, Sc, Primary, Enabled, Hover, Pressed,
                Focused && ShowFocusCues, HasDropDown, Danger, Theme.Current);
        }
    }

    /// <summary>Kleine Pille mit der Versionsnummer – Klick öffnet das Info-Fenster.</summary>
    internal sealed class VersionPill : ModernControl
    {
        public VersionPill() { TabStop = true; }

        protected override int BaseHeight { get { return 21; } }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Space || e.KeyCode == Keys.Enter) { OnClick(EventArgs.Empty); e.Handled = true; }
            base.OnKeyDown(e);
        }

        protected override void OnTextChanged(EventArgs e) { Invalidate(); base.OnTextChanged(e); }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = Prepare(e);
            Palette p = Theme.Current;
            float sc = UiFactor;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Color accent = Theme.Accent;
            Color textColor = p.Dark ? Theme.Blend(accent, Color.White, 0.45f) : Theme.Blend(accent, Color.Black, 0.25f);
            using (GraphicsPath path = Theme.RoundRect(r, r.Height / 2f))
            {
                using (SolidBrush b = new SolidBrush(Theme.WithAlpha(accent, Hover ? 55 : 28))) g.FillPath(b, path);
                using (Pen pen = new Pen(Theme.WithAlpha(accent, Hover ? 140 : 70), 1f)) g.DrawPath(pen, path);
            }
            // Text waagrecht und senkrecht mittig, mit TextRenderer ohne Innenabstand (wie gemessen)
            using (Font f = Theme.UiFont(10.5f * sc, FontStyle.Regular))
                TextRenderer.DrawText(g, Text, f, new Rectangle(0, 0, Width, Height), textColor,
                    TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix |
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }
    }

    /// <summary>Abgerundete "Karte" als Gruppierung.</summary>
    internal sealed class Card : Panel
    {
        public string Title { get; set; }
        public float UiScale = 1f;

        public Card()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(p.Back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath path = Theme.RoundRect(r, 8f * UiScale))
            {
                using (SolidBrush b = new SolidBrush(p.Card)) g.FillPath(b, path);
                using (Pen pen = new Pen(p.CardBorder, 1f)) g.DrawPath(pen, path);
            }
            if (!string.IsNullOrEmpty(Title))
            {
                using (Font f = Theme.UiFont(14.5f * UiScale, FontStyle.Bold))
                using (SolidBrush b = new SolidBrush(p.Text))
                    g.DrawString(Title, f, b, 18f * UiScale, 14f * UiScale);
            }
        }
    }

    /// <summary>Label, das seinen Text ohne Innenabstand zeichnet und misst (TextRenderer mit NoPadding).</summary>
    internal sealed class NoPaddingLabel : Label
    {
        private const TextFormatFlags Flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix;

        public NoPaddingLabel()
        {
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
        }

        public override Size GetPreferredSize(Size proposedSize)
        {
            return TextRenderer.MeasureText(Text, Font, Size.Empty, Flags);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            TextRenderer.DrawText(e.Graphics, Text, Font, Point.Empty, ForeColor, BackColor, Flags);
        }

        /// <summary>Rechter Rand der tatsächlich gezeichneten Schrift (Pixel ab links, 0 = nicht ermittelbar).</summary>
        public static int InkRight(Label label)
        {
            Size size = TextRenderer.MeasureText(label.Text, label.Font, Size.Empty, Flags);
            int w = size.Width + size.Height, h = size.Height; // mit Reserve, falls die Messung zu knapp ist
            if (w <= 0 || h <= 0) return 0;
            try
            {
                using (Bitmap bmp = new Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format24bppRgb))
                {
                    using (Graphics g = Graphics.FromImage(bmp))
                    {
                        g.Clear(Color.White);
                        TextRenderer.DrawText(g, label.Text, label.Font, Point.Empty, Color.Black, Color.White, Flags);
                    }
                    for (int x = w - 1; x >= 0; x--)
                        for (int y = 0; y < h; y++)
                        {
                            Color c = bmp.GetPixel(x, y);
                            if (c.R < 160 || c.G < 160 || c.B < 160) return x + 1;
                        }
                }
            }
            catch { }
            return 0;
        }
    }

    /// <summary>
    /// Hinweisleiste "Neue Version verfügbar" mit "Jetzt aktualisieren", "Release-Seite" und "Später"
    /// (Vorlage: Fensterpositionen wiederherstellen).
    /// </summary>
    /// <summary>Art einer Meldung in der Statuszeile (Regel „Info- und Statuszeilen“).</summary>
    internal enum StatusKind { Info, Success, Warning, Error }

    /// <summary>
    /// Info- und Statuszeile (ab 1.105, Regel „Info- und Statuszeilen“, Referenz RDP Pilot 1.79): runde Ecken 4 × Skalierung,
    /// Fläche 8 % und Rand 28 % der Statusfarbe auf der Fensterfarbe, links das Symbol (Erfolg Haken grün, Hinweis Info in
    /// Akzentfarbe, Warnung orange, Fehler rot), Text in der Oberflächenschrift 10,5 pt, senkrecht mittig. Ohne Text leer.
    /// </summary>
    internal sealed class StatusLine : Control
    {
        private readonly float _sc;
        private StatusKind _kind = StatusKind.Info;
        private readonly ToolTip _tip = new ModernToolTip();

        public StatusLine(float scale)
        {
            _sc = scale;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint |
                     ControlStyles.ResizeRedraw, true);
            Font = Theme.UiFont(14f * scale, FontStyle.Regular); // 10,5 pt
            Text = "";
        }

        public StatusKind Kind { get { return _kind; } }

        public void SetMessage(string text, StatusKind kind)
        {
            _kind = kind;
            Text = text ?? "";
            _tip.SetToolTip(this, Text.Length > 0 ? Text : null);
            Invalidate();
        }

        /// <summary>Statusfarbe (Windows 11): Erfolg grün, Hinweis Akzentfarbe, Warnung orange, Fehler rot.</summary>
        internal static Color KindColor(StatusKind kind, Palette p)
        {
            switch (kind)
            {
                case StatusKind.Success: return p.Dark ? Color.FromArgb(108, 203, 95) : Color.FromArgb(15, 123, 15);
                case StatusKind.Warning: return p.Dark ? Color.FromArgb(252, 140, 50) : Color.FromArgb(202, 80, 16);
                case StatusKind.Error: return p.Dark ? Color.FromArgb(255, 153, 164) : Color.FromArgb(196, 43, 28);
                default: return Theme.Accent;
            }
        }

        private static string Glyph(StatusKind kind)
        {
            switch (kind)
            {
                case StatusKind.Success: return "\uE930"; // Haken im Kreis
                case StatusKind.Warning: return "\uE7BA"; // Warndreieck
                case StatusKind.Error: return "\uEA39";   // Fehler (Kreuz im Kreis)
                default: return "\uE946";                 // Info
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Theme.Current;
            e.Graphics.Clear(p.Back);
            if (string.IsNullOrEmpty(Text)) return;
            Color c = KindColor(_kind, p);
            e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath path = Theme.RoundRect(r, 4 * _sc))
            using (SolidBrush fill = new SolidBrush(Theme.Blend(p.Back, c, 0.08f)))
            using (Pen pen = new Pen(Theme.Blend(p.Back, c, 0.28f)))
            {
                e.Graphics.FillPath(fill, path);
                e.Graphics.DrawPath(pen, path);
            }
            int pad = (int)Math.Round(10 * _sc);
            int iconW = (int)Math.Round(16 * _sc);
            using (Font icon = new Font(Theme.IconFontName, 15f * _sc, FontStyle.Regular, GraphicsUnit.Pixel)) // 11 pt
            {
                Rectangle ir = new Rectangle(pad, 0, iconW, Height);
                TextRenderer.DrawText(e.Graphics, Glyph(_kind), icon, ir, c,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding | TextFormatFlags.SingleLine);
            }
            int tx = pad + iconW + (int)Math.Round(8 * _sc);
            Rectangle tr = new Rectangle(tx, 0, Math.Max(0, Width - tx - pad), Height);
            TextRenderer.DrawText(e.Graphics, Text, Font, tr, p.Text,
                TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.SingleLine |
                TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing) _tip.Dispose();
            base.Dispose(disposing);
        }
    }

    /// <summary>Fußzeile wie in allen Projekten: links Copyright, rechts GS-Logo mit Name und Website (anklickbar).</summary>
    internal sealed class SignatureFooter : Control
    {
        public const string Url = "https://www.westmc002.de";
        private const string Name1 = "Günther Schoder";
        private const string Name2 = "www.westmc002.de";
        private static Image _logo;
        private static bool _logoLoaded;
        private readonly float k;
        private Rectangle _link;
        private bool _hover;

        public SignatureFooter(float scale)
        {
            k = scale;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw, true);
        }

        /// <summary>GS-Logo: eingebettet in der EXE (fehlt es, steht nur der Text da).</summary>
        public static Image Logo
        {
            get
            {
                if (_logoLoaded) return _logo;
                _logoLoaded = true;
                try
                {
                    using (Stream s = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("GS-Logo.png"))
                    {
                        if (s != null)
                        {
                            using (Image img = Image.FromStream(s)) _logo = new Bitmap(img);
                            return _logo;
                        }
                    }
                }
                catch { _logo = null; }
                return _logo;
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Palette p = Theme.Current;
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;

            // Flache Zeile in Fensterfarbe: kein eigener Hintergrund, kein Rahmen, keine runden Ecken

            Color muted = p.SubText;
            int pad = (int)(28 * k);
            int right = Width - pad;
            using (Font f1 = new Font("Segoe UI Semibold", 9.5f))
            using (Font f2 = new Font("Segoe UI", 9f, _hover ? FontStyle.Underline : FontStyle.Regular))
            using (Font f3 = new Font("Segoe UI", 9f))
            {
                TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.SingleLine;
                Size s1 = TextRenderer.MeasureText(g, Name1, f1, Size.Empty, flags);
                Size s2 = TextRenderer.MeasureText(g, Name2, f2, Size.Empty, flags);
                int tw = Math.Max(s1.Width, s2.Width);
                // Zeilen überlappen, damit der Textblock nicht höher wirkt als das Logo (Schrifthöhe enthält
                // oben/unten Leerraum für Ober- und Unterlängen). Abgestuft nach globaler Vorgabe:
                // 100 % 1 px, 125 % 2 px, ab 150 % 3 × Skalierung
                int gap = k >= 1.5 ? -(int)Math.Round(3 * k) : (k >= 1.25 ? -2 : -1);
                int th = s1.Height + gap + s2.Height;
                int top = (Height - th) / 2;
                int tx = right - tw;
                TextRenderer.DrawText(g, Name1, f1, new Point(tx, top), p.Text, flags);
                TextRenderer.DrawText(g, Name2, f2, new Point(tx, top + s1.Height + gap), _hover ? Theme.Accent : muted, flags);
                _link = new Rectangle(tx, top, tw, th);

                Image logo = Logo;
                if (logo != null)
                {
                    int lh = (int)(26 * k);
                    int lw = logo.Width * lh / Math.Max(1, logo.Height);
                    Rectangle r = new Rectangle(tx - (int)(10 * k) - lw, (Height - lh) / 2, lw, lh);
                    g.DrawImage(logo, r);
                    _link = Rectangle.Union(_link, r);
                }

                string left = "© " + DateTime.Now.Year + " · " + AppInfo.Name;
                Size s3 = TextRenderer.MeasureText(g, left, f3, Size.Empty, flags);
                TextRenderer.DrawText(g, left, f3, new Point(pad, (Height - s3.Height) / 2), muted, flags);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            bool h = _link.Contains(e.Location);
            if (h != _hover) { _hover = h; Cursor = h ? Cursors.Hand : Cursors.Default; Invalidate(); }
            base.OnMouseMove(e);
        }

        protected override void OnMouseLeave(EventArgs e)
        {
            if (_hover) { _hover = false; Cursor = Cursors.Default; Invalidate(); }
            base.OnMouseLeave(e);
        }

        protected override void OnMouseClick(MouseEventArgs e)
        {
            if (e.Button == MouseButtons.Left && _link.Contains(e.Location))
            {
                try { Oeffnen.Ziel(Url, false); } // auch als Administrator nur mit normalen Rechten
                catch { }
            }
            base.OnMouseClick(e);
        }
    }

    /// <summary>Hinweisleiste „Neue Version verfügbar“ (Vorlage WindowGrid).</summary>
    internal sealed class UpdateBar : Control
    {
        public readonly ModernButton Install = new ModernButton();
        public readonly ModernButton Page = new ModernButton();
        public readonly ModernButton Later = new ModernButton();
        private readonly float _sc;

        /// <summary>Für die zweizeilige Form bei wenig Platz ("Neue Version x" / "Installiert ist y").</summary>
        public string NewVersion, Installed;

        public UpdateBar(float scale)
        {
            _sc = scale;
            SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                     ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor, true);
            // Knöpfe wie in einer Kartenzeile (32 hoch, mindestens 96, 12 Rand, 10 pt, Symbol links, 10 Abstand)
            Install.Text = L.T("Jetzt aktualisieren");
            Install.Primary = true;
            Install.Glyph = "\uE896"; // Download
            Page.Text = L.T("Release-Seite");
            Page.Glyph = "\uE774";    // Globus
            Later.Text = L.T("Später");
            Later.Glyph = "\uE823";   // Uhr
            foreach (ModernButton b in new[] { Install, Page, Later })
            {
                b.Kind = ButtonKind.Row;
                b.Size = new Size(b.PreferredWidth(_sc), S(32));
            }
            Controls.Add(Install);
            Controls.Add(Page);
            Controls.Add(Later);
        }

        private int S(float v) { return (int)Math.Round(v * _sc); }

        protected override void OnTextChanged(EventArgs e) { base.OnTextChanged(e); Invalidate(); }

        protected override void OnLayout(LayoutEventArgs e)
        {
            base.OnLayout(e);
            int x = Width - S(10);
            foreach (ModernButton b in new[] { Later, Page, Install })
            {
                x -= b.Width;
                b.Location = new Point(x, (Height - b.Height) / 2);
                x -= S(10);
            }
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Palette p = Theme.Current;
            g.Clear(p.Back);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            Color fill = Theme.Blend(p.Back, Theme.Accent, 0.14f);
            // Knöpfe füllen ihre Ecken mit BackColor: auf die Farbe der Leiste setzen, sonst stehen dort
            // helle bzw. dunkle Ecken in Fensterfarbe
            foreach (ModernButton b in new[] { Install, Page, Later })
                if (b.BackColor != fill) b.BackColor = fill;
            using (GraphicsPath path = Theme.RoundRect(r, 8f * _sc))
            using (SolidBrush brush = new SolidBrush(fill))
            using (Pen pen = new Pen(Theme.Blend(p.Back, Theme.Accent, 0.45f)))
            {
                g.FillPath(brush, path);
                g.DrawPath(pen, path);
            }
            int x = S(16);
            if (Theme.IconFontName != null)
            {
                using (Font icon = new Font(Theme.IconFontName, 14f * _sc, GraphicsUnit.Pixel))
                    TextRenderer.DrawText(g, MenuHelper.Download.ToString(), icon, new Rectangle(x, 0, S(20), Height), Theme.Accent,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.NoPadding);
                x += S(34);
            }
            int right = Install.Left - S(12);
            const TextFormatFlags one = TextFormatFlags.Left | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine |
                                        TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix;
            int room = Math.Max(10, right - x);
            using (Font f = Theme.UiFont(13.5f * _sc, FontStyle.Bold))
            {
                bool fits = TextRenderer.MeasureText(g, Text, f, Size.Empty, TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width <= room;
                if (fits || string.IsNullOrEmpty(NewVersion))
                    TextRenderer.DrawText(g, Text, f, new Rectangle(x, 0, room, Height), p.Text, one);
                else
                {
                    // wenig Platz: zweizeilig – oben fett "Neue Version x", darunter grau "Installiert ist y"
                    using (Font small = Theme.UiFont(12f * _sc, FontStyle.Regular))
                    {
                        int h1 = TextRenderer.MeasureText(g, "Ag", f, Size.Empty, TextFormatFlags.NoPadding).Height;
                        int h2 = TextRenderer.MeasureText(g, "Ag", small, Size.Empty, TextFormatFlags.NoPadding).Height;
                        int top = (Height - h1 - h2 - S(2)) / 2;
                        TextFormatFlags np = TextFormatFlags.Left | TextFormatFlags.Top | TextFormatFlags.SingleLine |
                                             TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding;
                        TextRenderer.DrawText(g, L.F("Neue Version {0}", NewVersion), f, new Rectangle(x, top, room, h1), p.Text, np);
                        TextRenderer.DrawText(g, L.F("Installiert ist {0}", Installed), small, new Rectangle(x, top + h1 + S(2), room, h2), p.SubText, np);
                    }
                }
            }
        }
    }
}