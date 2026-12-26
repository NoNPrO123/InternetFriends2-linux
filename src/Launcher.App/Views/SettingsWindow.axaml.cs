using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Launcher.App.Controls;
using Launcher.Core;

namespace Launcher.App.Views;

public partial class SettingsWindow : Window
{
    private readonly LauncherPreferences draft;
    private readonly LauncherPaths paths;
    private readonly int maxMemoryMb;

    public LauncherPreferences Result => draft;

    public SettingsWindow() : this(new LauncherPreferences(), new LauncherPaths())
    {
    }

    public SettingsWindow(LauncherPreferences current, LauncherPaths paths)
    {
        InitializeComponent();
        draft = current.Copy();
        this.paths = paths;
        maxMemoryMb = Math.Max(512,
            (int)Math.Min(int.MaxValue, GC.GetGCMemoryInfo().TotalAvailableMemoryBytes / 1024 / 1024) / 512 * 512);

        LaunchAfterCheck.IsChecked = draft.LaunchAfterInstall;
        HideLauncherCheck.IsChecked = draft.HideLauncherOnGameStart;
        GameDirectoryBox.Text = string.IsNullOrWhiteSpace(draft.GameDirectory)
            ? paths.DefaultInstance
            : draft.GameDirectory;
        JavaPathBox.Text = draft.JavaPath;

        MemorySlider.Maximum = maxMemoryMb;
        MemorySlider.Value = SnapMemory(Math.Clamp(draft.MemoryMb, 512, maxMemoryMb));
        MemoryLimitText.Text = $"Лимит: {(double)maxMemoryMb / 1024:0.#} GB";
        UpdateMemoryText();
        // Subscribe only after all named controls have been initialized, otherwise
        // ValueChanged can fire during InitializeComponent and crash on null fields.
        MemorySlider.ValueChanged += OnMemoryChanged;
    }

    private void OnMemoryChanged(object? sender, Avalonia.Controls.Primitives.RangeBaseValueChangedEventArgs e)
    {
        if (MemorySlider == null || MemoryValueText == null)
            return;

        var snapped = SnapMemory((int)e.NewValue);
        if (Math.Abs(snapped - e.NewValue) > 1)
        {
            MemorySlider.Value = snapped;
            return;
        }
        UpdateMemoryText();
    }

    private void UpdateMemoryText()
    {
        var mb = (int)MemorySlider.Value;
        MemoryValueText.Text = mb >= 1024 ? $"{(double)mb / 1024:0.#} GB ({mb} MB)" : $"{mb} MB";
    }

    private static int SnapMemory(int value) =>
        Math.Max(512, (int)Math.Round(value / 512.0, MidpointRounding.AwayFromZero) * 512);

    private async void OnBrowseGameDirectoryClick(object? sender, RoutedEventArgs e)
    {
        var start = Directory.Exists(GameDirectoryBox.Text) ? GameDirectoryBox.Text : paths.Root;
        var folders = await StorageProvider.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = "Выберите папку, где хранить игру Internet Friends 2",
            AllowMultiple = false
        });
        if (folders.Count > 0)
        {
            var local = folders[0].TryGetLocalPath();
            if (!string.IsNullOrWhiteSpace(local))
                GameDirectoryBox.Text = local;
        }
    }

    private async void OnBrowseJavaClick(object? sender, RoutedEventArgs e)
    {
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Выберите Java 21",
            AllowMultiple = false,
            FileTypeFilter = [new FilePickerFileType("Java executable") { Patterns = ["java", "java.exe", "javaw.exe"] }, FilePickerFileTypes.All]
        });
        if (files.Count > 0)
        {
            var local = files[0].TryGetLocalPath();
            if (!string.IsNullOrWhiteSpace(local))
                JavaPathBox.Text = local;
        }
    }

    private void OnOpenLogsClick(object? sender, RoutedEventArgs e)
    {
        Directory.CreateDirectory(paths.Root);
        MainWindow.OpenInFileManager(paths.Root);
    }

    private async void OnExportLogsClick(object? sender, RoutedEventArgs e)
    {
        var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Экспорт логов Internet Friends 2",
            SuggestedFileName = "InternetFriends2-logs.zip",
            DefaultExtension = "zip",
            FileTypeChoices = [new FilePickerFileType("ZIP архив") { Patterns = ["*.zip"] }]
        });
        if (file == null)
            return;

        var destination = file.TryGetLocalPath();
        if (string.IsNullOrWhiteSpace(destination))
            return;

        var files = new List<string>();
        if (Directory.Exists(paths.Root))
            files.AddRange(Directory.GetFiles(paths.Root, "*.log", SearchOption.TopDirectoryOnly));

        var instance = paths.GetInstance(draft);
        var gameLogs = Path.Combine(instance, "logs");
        if (Directory.Exists(gameLogs))
            files.AddRange(Directory.GetFiles(gameLogs, "*.log", SearchOption.TopDirectoryOnly));

        var crashReports = Path.Combine(instance, "crash-reports");
        if (Directory.Exists(crashReports))
            files.AddRange(Directory.GetFiles(crashReports, "*.txt", SearchOption.TopDirectoryOnly));

        await using var archive = ZipFile.Open(destination, ZipArchiveMode.Create);
        foreach (var item in files.Distinct(StringComparer.OrdinalIgnoreCase))
            archive.CreateEntryFromFile(item, Path.GetFileName(item));

        await MessageDialog.ShowAsync(this, "Экспорт логов", $"Экспортировано файлов: {files.Count}");
    }

    private async void OnSaveClick(object? sender, RoutedEventArgs e)
    {
        var gameDir = (GameDirectoryBox.Text ?? "").Trim().Trim('"');
        if (string.IsNullOrWhiteSpace(gameDir) || !Path.IsPathRooted(gameDir))
        {
            await MessageDialog.ShowAsync(this, "Путь к игре", "Укажите полный путь к папке игры.");
            return;
        }

        var javaPath = (JavaPathBox.Text ?? "").Trim().Trim('"');
        if (!string.IsNullOrEmpty(javaPath))
        {
            if (!File.Exists(javaPath))
            {
                await MessageDialog.ShowAsync(this, "Путь к Java", "Выберите существующий исполняемый файл Java.");
                return;
            }

            var name = Path.GetFileName(javaPath);
            if (!name.Equals("java", StringComparison.OrdinalIgnoreCase)
                && !name.Equals("java.exe", StringComparison.OrdinalIgnoreCase)
                && !name.Equals("javaw.exe", StringComparison.OrdinalIgnoreCase))
            {
                await MessageDialog.ShowAsync(this, "Путь к Java", "Выберите существующий java или javaw.");
                return;
            }
        }

        draft.LaunchAfterInstall = LaunchAfterCheck.IsChecked == true;
        draft.HideLauncherOnGameStart = HideLauncherCheck.IsChecked == true;
        draft.GameDirectory = Path.GetFullPath(gameDir);
        draft.JavaVersion = 21;
        draft.JavaPath = javaPath;
        draft.MemoryMb = (int)MemorySlider.Value;
        Close(true);
    }

    private void OnCancelClick(object? sender, RoutedEventArgs e) => Close(false);
}
