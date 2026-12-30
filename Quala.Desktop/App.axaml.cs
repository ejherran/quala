// SPDX-License-Identifier: GPL-3.0-or-later
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;

namespace Quala.Desktop;

public partial class App : Application
{
    readonly DesktopPlatform? platform;
    readonly byte command;
    MainWindow? home;
    internal Func<DesktopPlatform, MainWindow>? CreateHome { get; init; }
    internal Task Shutdown => home?.Shutdown ?? Task.CompletedTask;
    public App() { }
    public App(DesktopPlatform platform, byte command) { this.platform = platform; this.command = command; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (platform != null && ApplicationLifetime is IClassicDesktopStyleApplicationLifetime lifetime)
        {
            home = CreateHome?.Invoke(platform) ?? new MainWindow(platform);
            lifetime.MainWindow = home;
            lifetime.ShutdownMode = ShutdownMode.OnMainWindowClose;
            if (platform.MinimizeToTray)
            {
                var menu = new NativeMenu();
                void Add(string label, Action run)
                {
                    var item = new NativeMenuItem(label);
                    item.Click += (_, _) => run();
                    menu.Items.Add(item);
                }
                Add("Abrir Quala", home.Open);
                Add("Seleccionar área", () => home.Capture(false));
                Add("Salir", home.Close);
                using var icon = AssetLoader.Open(new Uri("avares://Quala.Desktop/Assets/quala.png"));
                var tray = new TrayIcon { Icon = new WindowIcon(icon), ToolTipText = "Quala", Menu = menu, IsVisible = true };
                tray.Clicked += (_, _) => home.Open();
                TrayIcon.SetIcons(this, new TrayIcons { tray });
                lifetime.Exit += (_, _) => tray.Dispose();
            }
            if (command != 0)
            {
                // A shortcut can also start the first instance over a running game.
                home.ShowActivated = false;
                home.WindowState = WindowState.Minimized;
                home.Opened += FirstCapture;
            }
        }
        base.OnFrameworkInitializationCompleted();
    }

    void FirstCapture(object? sender, EventArgs e)
    {
        home!.Opened -= FirstCapture;
        Dispatcher.UIThread.Post(() =>
        {
            if (platform!.MinimizeToTray) home.Hide();
            Handle(command);
        }, DispatcherPriority.Background);
    }

    internal void Handle(byte request)
    {
        if (request == 0) home?.Open();
        else if (request is 1 or 2) home?.Capture(request == 2);
    }
}
