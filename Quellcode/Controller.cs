// FlatOut 2 Controller – Menüs von FlatOut 2 mit dem Controller bedienen
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Drawing;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace FlatOut2Controller
{
    /// <summary>Zustand eines Controllers, unabhängig von der Bauart.</summary>
    internal struct Zustand
    {
        public bool Verbunden, Xbox;
        /// <summary>Nur für Namen und Symbole.</summary>
        public Bauart Bauart;
        public uint Knoepfe;                // Bit 0 = erster Knopf
        public bool Hoch, Runter, Links, Rechts;
        public float StickX, StickY;        // -1..1, oben ist positiv
    }

    /// <summary>
    /// Erkannter Controller. WiePlayStation: Hersteller unbekannt, die meisten Nachbauten benutzen diese Reihenfolge.
    /// LogitechNummern: Dual Action und RumblePad 2, auf den Knöpfen stehen die Nummern 1 bis 10.
    /// Unbekannt: Reihenfolge nicht bekannt, die Knöpfe heißen nur nach ihrer Nummer.
    /// </summary>
    internal enum Bauart { Xbox, PlayStation4, PlayStation5, WiePlayStation, Nintendo, Logitech, LogitechNummern, Unbekannt }

    internal enum KnopfForm { Text, Kreuz, Kreis, Quadrat, Dreieck, Buchstabe, Schulter, Stick, Linien, Fenster }

    /// <summary>Wie ein Knopf dargestellt wird. Bei Buchstabe, Schulter und Stick steht der Name im Symbol, sonst daneben.</summary>
    internal struct KnopfBild
    {
        public KnopfForm Form;
        public string Text;
        /// <summary>Farbe von Buchstabenknöpfen, leer = neutral.</summary>
        public Color Farbe;

        public KnopfBild(KnopfForm form, string text) { Form = form; Text = text; Farbe = Color.Empty; }
    }

    /// <summary>
    /// Liest den ersten Controller: Xbox-Controller über XInput, alle anderen
    /// über die Joystick-Schnittstelle von Windows (winmm).
    /// </summary>
    internal sealed class ControllerLeser
    {
        private const int SuchPause = 2000;     // leere Anschlüsse abzufragen ist langsam
        private const byte TriggerSchwelle = 60;
        // Reihenfolge der Knöpfe je Bauart
        private static readonly string[] XboxNamen =
            { "A", "B", "X", "Y", "LB", "RB", "Ansicht", "Menü", "LS", "RS", "LT", "RT" };
        private static readonly string[] PlayStation4Namen =
            { "Quadrat", "Kreuz", "Kreis", "Dreieck", "L1", "R1", "L2", "R2", "Share", "Options", "L3", "R3", "PS", "Touchpad" };
        private static readonly string[] PlayStation5Namen =
            { "Quadrat", "Kreuz", "Kreis", "Dreieck", "L1", "R1", "L2", "R2", "Create", "Options", "L3", "R3", "PS", "Touchpad" };
        private static readonly string[] NintendoNamen =
            { "B", "A", "Y", "X", "L", "R", "ZL", "ZR", "Minus", "Plus", "LS", "RS", "Home", "Capture" };
        private static readonly string[] LogitechNamen =
            { "X", "A", "B", "Y", "LB", "RB", "LT", "RT", "Back", "Start", "LS", "RS" };
        private static readonly string[] LogitechNummern =
            { "1", "2", "3", "4", "5", "6", "7", "8", "9", "10", "LS", "RS" };
        private static readonly ushort[] XboxBits =
            { 0x1000, 0x2000, 0x4000, 0x8000, 0x0100, 0x0200, 0x0020, 0x0010, 0x0040, 0x0080 };

        private int xbox = -1, joystick = -1;
        private int letzteSuche;
        private bool gesucht;
        private Bauart bauart;

        public static KnopfBild Bild(Bauart art, int knopf)
        {
            if (knopf < 0) return new KnopfBild(KnopfForm.Text, "–");
            string[] namen = art == Bauart.Xbox ? XboxNamen : art == Bauart.PlayStation5 ? PlayStation5Namen
                : art == Bauart.PlayStation4 || art == Bauart.WiePlayStation ? PlayStation4Namen
                : art == Bauart.Nintendo ? NintendoNamen : art == Bauart.Logitech ? LogitechNamen : art == Bauart.LogitechNummern ? LogitechNummern : new string[0];
            if (knopf >= namen.Length) return new KnopfBild(KnopfForm.Text, L.F("Knopf {0}", knopf + 1));
            string name = namen[knopf];
            var bild = new KnopfBild(KnopfForm.Text, L.T(name));
            switch (name)
            {
                case "Quadrat": bild.Form = KnopfForm.Quadrat; break;
                case "Kreuz": bild.Form = KnopfForm.Kreuz; break;
                case "Kreis": bild.Form = KnopfForm.Kreis; break;
                case "Dreieck": bild.Form = KnopfForm.Dreieck; break;
                case "Menü": case "Options": bild.Form = KnopfForm.Linien; break;
                case "Ansicht": bild.Form = KnopfForm.Fenster; break;
                case "Minus": bild.Form = KnopfForm.Buchstabe; bild.Text = "\u2212"; break;
                case "Plus": bild.Form = KnopfForm.Buchstabe; bild.Text = "+"; break;
                case "1": case "2": case "3": case "4": case "9": case "10": bild.Form = KnopfForm.Buchstabe; break;
                case "LS": case "RS": case "L3": case "R3": bild.Form = KnopfForm.Stick; break;
                case "A": case "B": case "X": case "Y":
                    bild.Form = KnopfForm.Buchstabe;
                    if (art != Bauart.Nintendo)
                        bild.Farbe = name == "A" ? Color.FromArgb(16, 124, 16) : name == "B" ? Color.FromArgb(196, 43, 28)
                            : name == "X" ? Color.FromArgb(0, 103, 192) : Color.FromArgb(202, 138, 4);
                    break;
                default:
                    if (name.Length <= 2 && name != "PS") bild.Form = KnopfForm.Schulter;
                    break;
            }
            return bild;
        }

        /// <summary>Name für die Zeile „Verbindung“ und das Tray-Menü.</summary>
        public static string BauartName(Bauart art)
        {
            switch (art)
            {
                case Bauart.Xbox: return L.T("Xbox-Controller");
                case Bauart.PlayStation4: return L.T("PlayStation-4-Controller");
                case Bauart.PlayStation5: return L.T("PlayStation-5-Controller");
                case Bauart.Nintendo: return L.T("Nintendo-Controller");
                case Bauart.Logitech: case Bauart.LogitechNummern: return L.T("Logitech-Controller");
                default: return L.T("Controller");
            }
        }

        /// <summary>
        /// Bauart nach USB-Hersteller- und Gerätenummer. Nur Geräte mit bekannter Knopfreihenfolge bekommen eigene Namen.
        /// Logitech hat die Nummern doppelt vergeben: F310, F510 und F710 (Schalter auf D) melden sich wie Dual Action, RumblePad 2
        /// und Cordless RumblePad 2. Nur der Gerätename unterscheidet sie; im Zweifel gelten die Nummern.
        /// </summary>
        public static Bauart BauartVon(int hersteller, int geraet, string name)
        {
            switch (hersteller)
            {
                case 0x054C: // Sony
                    if (geraet == 0x05C4 || geraet == 0x09CC || geraet == 0x0BA0) return Bauart.PlayStation4;
                    return geraet == 0x0CE6 || geraet == 0x0DF2 ? Bauart.PlayStation5 : Bauart.WiePlayStation;
                case 0x057E: return geraet == 0x2009 ? Bauart.Nintendo : Bauart.Unbekannt;           // Switch Pro Controller
                case 0x046D: return geraet != 0xC216 && geraet != 0xC218 && geraet != 0xC219 ? Bauart.Unbekannt
                        : name != null && (name.Contains("F310") || name.Contains("F510") || name.Contains("F710")) ? Bauart.Logitech : Bauart.LogitechNummern;
                default: return Bauart.WiePlayStation;
            }
        }

        private static Bauart BauartLesen(int nummer)
        {
            const int groesse = 728; // JOYCAPSW
            var puffer = new byte[groesse];
            try { if (joyGetDevCaps(new UIntPtr((uint)nummer), puffer, groesse) != 0) return Bauart.Unbekannt; }
            catch (EntryPointNotFoundException) { return Bauart.Unbekannt; }
            int hersteller = BitConverter.ToUInt16(puffer, 0), geraet = BitConverter.ToUInt16(puffer, 2);
            return BauartVon(hersteller, geraet, GeraeteName(hersteller, geraet));
        }

        /// <summary>Name aus der Gamecontroller-Liste von Windows oder null.</summary>
        private static string GeraeteName(int hersteller, int geraet)
        {
            string pfad = string.Format(@"System\CurrentControlSet\Control\MediaProperties\PrivateProperties\Joystick\OEM\VID_{0:X4}&PID_{1:X4}", hersteller, geraet);
            foreach (RegistryKey wurzel in new[] { Registry.CurrentUser, Registry.LocalMachine })
                try
                {
                    using (RegistryKey r = wurzel.OpenSubKey(pfad))
                    {
                        string name = r == null ? null : r.GetValue("OEMName") as string;
                        if (!string.IsNullOrEmpty(name)) return name;
                    }
                }
                catch (Exception) { } // nur für die Anzeige
            return null;
        }

        public Zustand Lesen()
        {
            Zustand z;
            if (xbox >= 0)
            {
                if (XboxLesen(xbox, out z)) return z;
                xbox = -1; gesucht = false;
            }

            int jetzt = Environment.TickCount;
            if (!gesucht || unchecked(jetzt - letzteSuche) >= SuchPause)
            {
                gesucht = true; letzteSuche = jetzt;
                // Xbox hat Vorrang, weil diese Controller auch in winmm auftauchen
                for (int i = 0; i < 4; i++)
                    if (XboxLesen(i, out z)) { xbox = i; joystick = -1; return z; }
                if (joystick < 0)
                    for (int i = 0; i < 16; i++)
                        if (JoystickLesen(i, out z)) { joystick = i; bauart = BauartLesen(i); z.Bauart = bauart; return z; }
            }

            if (joystick >= 0)
            {
                if (JoystickLesen(joystick, out z)) { z.Bauart = bauart; return z; }
                joystick = -1;
            }
            return new Zustand();
        }

        private static bool XboxLesen(int nummer, out Zustand z)
        {
            z = new Zustand();
            XInputState s;
            try { if (XInputGetState((uint)nummer, out s) != 0) return false; }
            catch (DllNotFoundException) { return false; }
            catch (EntryPointNotFoundException) { return false; }

            z.Verbunden = true; z.Xbox = true;
            z.Hoch = (s.Buttons & 1) != 0;
            z.Runter = (s.Buttons & 2) != 0;
            z.Links = (s.Buttons & 4) != 0;
            z.Rechts = (s.Buttons & 8) != 0;
            for (int i = 0; i < XboxBits.Length; i++)
                if ((s.Buttons & XboxBits[i]) != 0) z.Knoepfe |= 1u << i;
            if (s.LeftTrigger > TriggerSchwelle) z.Knoepfe |= 1u << 10;
            if (s.RightTrigger > TriggerSchwelle) z.Knoepfe |= 1u << 11;
            z.StickX = s.LX / 32768f;
            z.StickY = s.LY / 32768f;
            return true;
        }

        private static bool JoystickLesen(int nummer, out Zustand z)
        {
            z = new Zustand();
            var j = new JoyInfoEx();
            j.Size = (uint)Marshal.SizeOf(typeof(JoyInfoEx));
            j.Flags = 0xFF;                     // JOY_RETURNALL
            try { if (joyGetPosEx((uint)nummer, ref j) != 0) return false; }
            catch (DllNotFoundException) { return false; }

            z.Verbunden = true;
            z.Knoepfe = j.Buttons;
            if (j.Pov <= 35900)                 // Steuerkreuz in Hundertstel Grad, 65535 = Mitte
            {
                z.Hoch = j.Pov >= 29250 || j.Pov <= 6750;
                z.Rechts = j.Pov >= 2250 && j.Pov <= 15750;
                z.Runter = j.Pov >= 11250 && j.Pov <= 24750;
                z.Links = j.Pov >= 20250 && j.Pov <= 33750;
            }
            z.StickX = (j.X - 32767.5f) / 32767.5f;
            z.StickY = -(j.Y - 32767.5f) / 32767.5f;
            return true;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct XInputState
        {
            public uint Packet;
            public ushort Buttons;
            public byte LeftTrigger, RightTrigger;
            public short LX, LY, RX, RY;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct JoyInfoEx
        {
            public uint Size, Flags, X, Y, Z, R, U, V, Buttons, ButtonNumber, Pov, Reserved1, Reserved2;
        }

        [DllImport("xinput1_4.dll")]
        private static extern uint XInputGetState(uint index, out XInputState state);

        [DllImport("winmm.dll", EntryPoint = "joyGetDevCapsW")]
        private static extern uint joyGetDevCaps(UIntPtr id, [Out] byte[] caps, uint groesse);

        [DllImport("winmm.dll")]
        private static extern uint joyGetPosEx(uint id, ref JoyInfoEx info);
    }
}