using System;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Launcher.App.Controls;
using Launcher.Core;
using Launcher.Infrastructure;

namespace Launcher.App.Views;

public partial class MainWindow : Window
{
    private readonly LauncherPaths paths;
    private readonly SettingsService settings;
    private readonly PackService packService;
    private readonly AuthService authService;
    private readonly GameLauncherService gameLauncher;
    private LauncherPreferences preferences;
    private bool busy;
    private bool gameRunning;

    public MainWindow()
    {
        InitializeComponent();
        paths = new LauncherPaths();
        settings = new SettingsService(paths);
        packService = new PackService(paths);
        authService = new AuthService(paths);
        gameLauncher = new GameLauncherService(paths);
        preferences = settings.Load();

        NickBox.Text = settings.LoadNick();
        Opened += OnOpenedAsync;
    }

    private async void OnOpenedAsync(object? sender, EventArgs e)
    {
        UpdateModeUi();
        SetStatus("Проверяю версию лаунчера…");
        await RestoreAccountAsync();
    }

    private async Task RestoreAccountAsync()
    {
        var session = await authService.RestoreAsync();
        UpdateModeUi();
        if (preferences.AuthMode == "offline")
            SetStatus("Офлайн-режим: войдите под любым допустимым ником.");
        else
            SetStatus(session == null
                ? "Войдите в Microsoft-аккаунт с лицензией Minecraft Java Edition."
                : "Аккаунт Minecraft готов. Нажмите «Играть».");
    }

    private void OnHeaderPointerPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
        {
            if (WindowState == WindowState.Maximized)
                WindowState = WindowState.Normal;
            BeginMoveDrag(e);
        }
    }

    private void OnMinimizeClick(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;

    private void OnMaximizeClick(object? sender, RoutedEventArgs e) =>
        WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;

    private void OnCloseClick(object? sender, RoutedEventArgs e) => Close();

    private void OnNickChanged(object? sender, TextChangedEventArgs e)
    {
        settings.SaveNick(NickBox.Text ?? "");
    }

    private void UpdateModeUi()
    {
        var offline = preferences.AuthMode == "offline";
        NickBox.IsVisible = offline;
        LoginButton.IsVisible = !offline;
        ModeButton.Content = offline ? "ONLINE · MICROSOFT" : "ПЕРЕЙТИ В ОФЛАЙН";
        if (offline)
        {
            AccountText.Text = "ОФЛАЙН-ПРОФИЛЬ";
        }
        else
        {
            AccountText.Text = authService.Session == null
                ? "MICROSOFT / MINECRAFT JAVA"
                : "АККАУНТ: " + authService.Session.Username;
            LoginButton.Content = authService.Session == null
                ? "ВОЙТИ ЧЕРЕЗ MICROSOFT"
                : "СМЕНИТЬ MICROSOFT-АККАУНТ";
        }
    }

    private void OnModeClick(object? sender, RoutedEventArgs e)
    {
        preferences.AuthMode = preferences.AuthMode == "offline" ? "online" : "offline";
        settings.Save(preferences);
        UpdateModeUi();
        if (preferences.AuthMode == "offline")
            SetStatus("Офлайн-профиль: можно войти без Microsoft-аккаунта.");
        else
            SetStatus(authService.Session == null
                ? "Войдите в лицензионный аккаунт Minecraft Java Edition."
                : "Аккаунт Minecraft готов. Нажмите «Играть».");
    }

    private async void OnLoginClick(object? sender, RoutedEventArgs e)
    {
        if (busy)
            return;

        SetStatus("Открываю безопасный вход Microsoft…");
        try
        {
            var session = await authService.LoginInteractiveAsync();
            UpdateModeUi();
            SetStatus("Вход выполнен: " + session.Username + ". Лицензия Minecraft Java подтверждена.");
        }
        catch (OperationCanceledException)
        {
            SetStatus("Вход отменён. Чтобы играть, войдите в Microsoft-аккаунт.");
        }
        catch (Exception ex)
        {
            UpdateModeUi();
            SetStatus("Не удалось войти в Microsoft.");
            await MessageDialog.ShowAsync(this, "Вход в Minecraft",
                "Не удалось выполнить вход в Microsoft/Minecraft. Проверьте подключение и убедитесь, что у аккаунта есть Minecraft: Java Edition.\r\n\r\n" + ex.Message);
        }
    }

    private async void OnPlayClick(object? sender, RoutedEventArgs e)
    {
        if (busy)
            return;

        var session = await ResolveSessionAsync();
        if (session == null)
            return;

        await RunBusyAsync(async () =>
        {
            SetStatus("Проверяю обновление сборки…");
            var ok = await packService.EnsurePackCurrentAsync(SetStatus, SetProgress);
            if (!ok && !await PickPackFileAsync())
            {
                return;
            }

            var instance = paths.GetInstance(preferences);
            Directory.CreateDirectory(instance);

            var markerFile = paths.InstalledMarker(instance);
            var packHash = await HashUtil.GetSha256Async(paths.PackFile);
            var alreadyInstalled = File.Exists(markerFile)
                                   && File.ReadAllText(markerFile).Trim().Equals(packHash, StringComparison.OrdinalIgnoreCase);

            await packService.InstallPackAsync(instance, SetStatus, SetProgress);
            var versionName = packService.LastVersionName ?? await packService.ReadPackVersionAsync();

            if (!alreadyInstalled && !preferences.LaunchAfterInstall)
            {
                SetStatus("Сборка установлена. Нажмите «Играть», чтобы запустить её.");
                return;
            }

            SetStatus("Подключаюсь к аккаунту…");
            var process = await gameLauncher.LaunchAsync(instance, versionName, session,
                preferences.JavaPath, preferences.MemoryMb, SetStatus, SetProgress);

            SetGameRunning(true);
            process.Exited += (_, _) =>
            {
                Dispatcher.UIThread.Post(() =>
                {
                    SetGameRunning(false);
                    try
                    {
                        if (process.ExitCode != 0)
                            SetStatus("Игра завершилась с ошибкой. Лог: " + paths.LaunchLog);
                        if (preferences.HideLauncherOnGameStart)
                        {
                            Show();
                            WindowState = WindowState.Normal;
                            Activate();
                        }
                    }
                    catch
                    {
                        // Ignore process state after exit.
                    }
                });
            };

            SetStatus("Игра запущена. Можно закрыть лаунчер.");
            if (!process.HasExited && preferences.HideLauncherOnGameStart)
                Hide();
        });
    }

    private async Task<CmlLib.Core.Auth.MSession?> ResolveSessionAsync()
    {
        if (preferences.AuthMode == "offline")
        {
            var nick = (NickBox.Text ?? "").Trim();
            if (!Regex.IsMatch(nick, "^[A-Za-z0-9_]{3,16}$"))
            {
                await MessageDialog.ShowAsync(this, "Проверьте ник",
                    "Офлайн-ник должен содержать от 3 до 16 латинских букв, цифр или знаков подчёркивания.");
                NickBox.Focus();
                return null;
            }

            return AuthService.CreateOfflineSession(nick);
        }

        if (authService.Session == null)
            await authService.RestoreAsync();

        if (authService.Session == null)
        {
            SetStatus("Сначала войдите в Microsoft-аккаунт с лицензией Minecraft Java.");
            return null;
        }

        return authService.Session;
    }

    private async Task<bool> PickPackFileAsync()
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Сайт недоступен. Выберите файл сборки Internet Friends 2",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Modrinth modpack") { Patterns = ["*.mrpack"] }]
        });
        if (files.Count == 0)
            return false;

        var local = files[0].TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(local) || !File.Exists(local))
            return false;

        Directory.CreateDirectory(paths.Root);
        File.Copy(local, paths.PackFile, overwrite: true);
        return true;
    }

    private async Task RunBusyAsync(Func<Task> action)
    {
        busy = true;
        SetBusyUi(true);
        SetProgress(0);
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            SetStatus("Не удалось запустить: " + ex.Message);
            await MessageDialog.ShowAsync(this, "Internet Friends 2", ex.ToString());
        }
        finally
        {
            busy = false;
            SetBusyUi(false);
        }
    }

    private void SetBusyUi(bool value)
    {
        Dispatcher.UIThread.Post(() =>
        {
            ProgressBar.IsVisible = value;
            PlayButton.IsEnabled = !value;
            PlayButton.Content = value ? "ПОДГОТОВКА…" : gameRunning ? "✓   ИГРА ЗАПУЩЕНА" : "▶   ИГРАТЬ";
        });
    }

    private void SetGameRunning(bool value)
    {
        gameRunning = value;
        Dispatcher.UIThread.Post(() =>
        {
            PlayButton.Content = value ? "✓   ИГРА ЗАПУЩЕНА" : "▶   ИГРАТЬ";
        });
    }

    private void SetStatus(string text)
    {
        Dispatcher.UIThread.Post(() => StatusText.Text = text);
    }

    private void SetProgress(int value)
    {
        Dispatcher.UIThread.Post(() =>
        {
            ProgressBar.Value = Math.Clamp(value, 0, 100);
            ProgressBar.IsVisible = busy;
        });
    }

    private void OnFolderClick(object? sender, RoutedEventArgs e)
    {
        var instance = paths.GetInstance(preferences);
        Directory.CreateDirectory(instance);
        OpenInFileManager(instance);
    }

    private async void OnSettingsClick(object? sender, RoutedEventArgs e)
    {
        if (busy)
            return;

        var settingsWindow = new SettingsWindow(preferences, paths);
        var result = await settingsWindow.ShowDialog<bool>(this);
        if (result)
        {
            preferences = settingsWindow.Result;
            settings.Save(preferences);
            UpdateModeUi();
            SetStatus("Настройки сохранены.");
        }
    }

    public static void OpenInFileManager(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo("xdg-open", path) { UseShellExecute = false });
        }
        catch
        {
            // Ignore if xdg-open is unavailable.
        }
    }
}
