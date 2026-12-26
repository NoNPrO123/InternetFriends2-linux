using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Launcher.App.Controls;

public static class MessageDialog
{
    public static async Task ShowAsync(Window owner, string title, string message)
    {
        var dialog = new Window
        {
            Title = title,
            Width = 520,
            SizeToContent = SizeToContent.Height,
            CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = new SolidColorBrush(Color.Parse("#0B0B0F")),
            Foreground = Brushes.White
        };

        var ok = new Button
        {
            Content = "OK",
            Width = 96,
            Height = 36,
            HorizontalAlignment = HorizontalAlignment.Right,
            Margin = new Thickness(0, 20, 0, 0),
            Background = new SolidColorBrush(Color.Parse("#7C3AED")),
            Foreground = Brushes.White
        };
        ok.Click += (_, _) => dialog.Close();

        dialog.Content = new StackPanel
        {
            Margin = new Thickness(24),
            Spacing = 8,
            Children =
            {
                new TextBlock { Text = title, FontSize = 18, FontWeight = FontWeight.Bold, Foreground = Brushes.White },
                new TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, Foreground = new SolidColorBrush(Color.Parse("#E8E4EF")) },
                ok
            }
        };

        await dialog.ShowDialog(owner);
    }
}
