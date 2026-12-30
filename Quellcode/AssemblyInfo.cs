// FlatOut 2 Controller – Menüs von FlatOut 2 mit dem Controller bedienen
// Copyright (C) 2026 Günther Schoder · https://www.westmc002.de
// Lizenz: GNU General Public License v3.0 oder später (siehe LICENSE)
// SPDX-License-Identifier: GPL-3.0-or-later

using System.Reflection;
using System.Runtime.InteropServices;

[assembly: AssemblyTitle("FlatOut 2 Controller")]
[assembly: AssemblyDescription("Menüs von FlatOut 2 mit dem Controller bedienen")]
[assembly: AssemblyProduct("FlatOut 2 Controller")]
[assembly: AssemblyCopyright("© 2026 Günther Schoder")]
[assembly: ComVisible(false)]
// Alle DllImport-Aufrufe dieses Programms laden nur aus dem Windows-Systemordner, nie aus Programm- oder Arbeitsordner
[assembly: DefaultDllImportSearchPaths(DllImportSearchPath.System32)]