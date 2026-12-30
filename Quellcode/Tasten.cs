// FlatOut 2 Controller – Menüs von FlatOut 2 mit dem Controller bedienen
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System;
using System.Runtime.InteropServices;
using System.Threading;

namespace FlatOut2Controller
{
    internal enum Taste { Hoch, Runter, Links, Rechts, Enter, Esc, Entf }

    internal interface ITastenAusgabe
    {
        /// <summary>true, wenn Windows die Eingabe angenommen hat.</summary>
        bool Senden(Taste taste, bool gedrückt);
    }

    /// <summary>Sendet echte Tastencodes (Scancodes), die auch ältere Spiele annehmen.</summary>
    internal sealed class WindowsTasten : ITastenAusgabe
    {
        private readonly Func<bool> spielVorn;

        /// <param name="spielVorn">Wird direkt vor jedem Tastendruck noch einmal gefragt.</param>
        public WindowsTasten(Func<bool> spielVorn) { this.spielVorn = spielVorn; }

        private static readonly ushort[] Codes = { 0x48, 0x50, 0x4B, 0x4D, 0x1C, 0x01, 0x53 };
        private static readonly bool[] Erweitert = { true, true, true, true, false, false, true };

        public bool Senden(Taste taste, bool gedrückt)
        {
            // Loslassen immer senden, sonst bliebe eine Taste hängen
            if (gedrückt && !spielVorn()) return false;
            var e = new Eingabe();
            e.Typ = 1;                                          // INPUT_KEYBOARD
            e.Daten.Tastatur.Scan = Codes[(int)taste];
            e.Daten.Tastatur.Flags = 0x8u                       // KEYEVENTF_SCANCODE
                | (Erweitert[(int)taste] ? 0x1u : 0u)
                | (gedrückt ? 0u : 0x2u);
            return SendInput(1, new[] { e }, Marshal.SizeOf(typeof(Eingabe))) == 1;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Eingabe { public uint Typ; public Union Daten; }

        // Die Maus-Struktur ist die größte und bestimmt die Größe der Union
        [StructLayout(LayoutKind.Explicit)]
        private struct Union
        {
            [FieldOffset(0)] public Maus Maus;
            [FieldOffset(0)] public Tastatur Tastatur;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Maus { public int X, Y; public uint Data, Flags, Time; public IntPtr Extra; }

        [StructLayout(LayoutKind.Sequential)]
        private struct Tastatur { public ushort Vk, Scan; public uint Flags, Time; public IntPtr Extra; }

        [DllImport("user32.dll", SetLastError = true)]
        private static extern uint SendInput(uint anzahl, Eingabe[] eingaben, int groesse);
    }

    /// <summary>
    /// Übersetzt Controller-Eingaben in Tasten.
    /// Fahrautomatik: Wer Gas oder Bremse drückt, fährt. Dann wirkt nur noch
    /// der Pause-Knopf, damit beim Fahren kein Esc oder Enter ausgelöst wird.
    /// Gefahren wird im Spiel selbst mit dem Controller, dieses Programm schickt dafür keine Tasten.
    /// </summary>
    internal sealed class Uebersetzer
    {
        public const int FahrtNachlauf = 3000;      // ms ohne Gas/Bremse bis zum Menübetrieb
        private const int ErsteWiederholung = 450, Wiederholung = 130;
        private const float StickSchwelle = 0.6f;
        private const int AnzahlTasten = 7;
        /// <summary>Hat Windows eine Eingabe nicht angenommen: Abstand bis zum nächsten Versuch und Versuche beim Loslassen.</summary>
        private const int NeuerVersuch = 100, MaxLoslassen = 50;

        private readonly ITastenAusgabe ausgabe;
        private readonly bool[] unten = new bool[AnzahlTasten]; // nur, was Windows angenommen hat
        private readonly int[] naechste = new int[AnzahlTasten], fehler = new int[AnzahlTasten], fehlerZeit = new int[AnzahlTasten];
        // Eingaben (Bit 0-31 Knöpfe, 32-35 Richtungen), die erst losgelassen
        // werden müssen, bevor sie wieder zählen
        private ulong gesperrt = ulong.MaxValue;
        private bool pauseVorher, fahrSperre;
        private int letzteFahrt;

        public bool Faehrt { get; private set; }

        public Uebersetzer(ITastenAusgabe ausgabe) { this.ausgabe = ausgabe; }

        public void Aktualisieren(Zustand z, Einstellungen e, int jetzt, bool spielVorn)
        {
            ulong roh = z.Knoepfe;
            if (z.Hoch || (e.StickAlsRichtung && z.StickY > StickSchwelle)) roh |= 1UL << 32;
            if (z.Runter || (e.StickAlsRichtung && z.StickY < -StickSchwelle)) roh |= 1UL << 33;
            if (z.Links || (e.StickAlsRichtung && z.StickX < -StickSchwelle)) roh |= 1UL << 34;
            if (z.Rechts || (e.StickAlsRichtung && z.StickX > StickSchwelle)) roh |= 1UL << 35;

            if (!spielVorn || !z.Verbunden)
            {
                AllesLoslassen(jetzt);
                gesperrt = ulong.MaxValue;
                Faehrt = false; pauseVorher = false;
                return;
            }
            gesperrt &= roh;                        // losgelassene Knöpfe freigeben

            int[] b = e.Belegung(z.Xbox);
            ulong pauseBit = Bit(b[(int)Aktion.Pause]);
            bool pause = (roh & ~gesperrt & pauseBit) != 0;

            FahrtPruefen(e, b, roh, pause && !pauseVorher, jetzt);
            pauseVorher = pause;

            // Beim Fahren zählt nur Pause. Alles andere muss danach neu gedrückt werden.
            if (Faehrt) gesperrt |= roh & ~pauseBit;
            ulong aktiv = roh & ~gesperrt;

            Setzen(Taste.Hoch, (aktiv & 1UL << 32) != 0, true, jetzt);
            Setzen(Taste.Runter, (aktiv & 1UL << 33) != 0, true, jetzt);
            Setzen(Taste.Links, (aktiv & 1UL << 34) != 0, true, jetzt);
            Setzen(Taste.Rechts, (aktiv & 1UL << 35) != 0, true, jetzt);
            Setzen(Taste.Enter, (aktiv & Bit(b[(int)Aktion.Bestaetigen])) != 0, false, jetzt);
            Setzen(Taste.Esc, (aktiv & (Bit(b[(int)Aktion.Zurueck]) | pauseBit)) != 0, false, jetzt);
            Setzen(Taste.Entf, (aktiv & Bit(b[(int)Aktion.Loeschen])) != 0, false, jetzt);
        }

        private void FahrtPruefen(Einstellungen e, int[] b, ulong roh, bool pauseNeu, int jetzt)
        {
            if (!e.Fahrautomatik) { Faehrt = false; return; }

            // Ein Knopf, der auch im Menü gebraucht wird, darf keine Fahrt auslösen
            ulong menue = Bit(b[(int)Aktion.Bestaetigen]) | Bit(b[(int)Aktion.Zurueck])
                | Bit(b[(int)Aktion.Loeschen]) | Bit(b[(int)Aktion.Pause]);
            ulong fahrt = (Bit(b[(int)Aktion.Gas]) | Bit(b[(int)Aktion.Bremse])) & ~menue;
            bool gas = (roh & fahrt) != 0;

            if (!gas) fahrSperre = false;
            if (pauseNeu) { Faehrt = false; fahrSperre = gas; return; }
            if (gas && !fahrSperre) { Faehrt = true; letzteFahrt = jetzt; }
            else if (Faehrt && unchecked(jetzt - letzteFahrt) > FahrtNachlauf) Faehrt = false;
        }

        private void AllesLoslassen(int jetzt)
        {
            for (int i = 0; i < AnzahlTasten; i++) Setzen((Taste)i, false, false, jetzt);
        }

        /// <summary>Vor dem Beenden: Danach gibt es keinen weiteren Takt, deshalb gleich hier kurz wiederholen.</summary>
        public void EndgueltigLoslassen()
        {
            for (int versuch = 0; versuch < 5; versuch++)
            {
                bool offen = false;
                for (int i = 0; i < AnzahlTasten; i++)
                    if (unten[i]) { if (ausgabe.Senden((Taste)i, false)) unten[i] = false; else offen = true; }
                if (!offen) return;
                Thread.Sleep(20);
            }
            Log.Write("Tasten", "Loslassen vor dem Beenden von Windows nicht angenommen.");
        }

        private void Setzen(Taste t, bool soll, bool wiederholen, int jetzt)
        {
            int i = (int)t;
            if (soll != unten[i])
            {
                if (fehler[i] > 0 && unchecked(jetzt - fehlerZeit[i]) < NeuerVersuch) return;
                if (ausgabe.Senden(t, soll))
                {
                    unten[i] = soll;
                    fehler[i] = 0;
                    naechste[i] = unchecked(jetzt + ErsteWiederholung);
                    return;
                }
                // nicht angenommen: Der alte Zustand gilt weiter, bald noch einmal versuchen
                fehlerZeit[i] = jetzt;
                if (fehler[i] < MaxLoslassen) fehler[i]++;
                if (soll || fehler[i] < MaxLoslassen) return;
                unten[i] = false; // nicht endlos versuchen
                fehler[i] = 0;
                Log.Write("Tasten", "Loslassen von " + t + " nach " + MaxLoslassen + " Versuchen aufgegeben.");
                return;
            }
            fehler[i] = 0;
            if (soll && wiederholen && unchecked(jetzt - naechste[i]) >= 0)
            {
                naechste[i] = unchecked(jetzt + Wiederholung);
                ausgabe.Senden(t, true);
            }
        }

        private static ulong Bit(int knopf) { return knopf < 0 ? 0UL : 1UL << knopf; }
    }
}