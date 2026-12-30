// SPDX-License-Identifier: GPL-3.0-or-later
using System.Runtime.Versioning;
using Quala.Desktop;

[assembly: SupportedOSPlatform("windows")]

namespace Quala.Windows;

static class Program
{
    [STAThread]
    static int Main(string[] args) => Launcher.Start(new WindowsPlatform(), args);
}
