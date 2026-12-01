using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;

namespace CopperScreen;

internal sealed partial class MainWindow
{
    private async Task ShowUpdateCheckAsync(CopperScreenItchUpdates updates)
    {
        ReleaseInteractiveInput();
        var installed = typeof(MainWindow).Assembly.GetName().Version!;
        var installedLabel = installed.Revision > 0 ? installed.ToString() : installed.ToString(3);
        var status = SettingsNote("Checking itch.io for updates…");
        var dialog = new Window
        {
            Title = "Check for updates",
            Width = 440,
            CanResize = false,
            SizeToContent = SizeToContent.Height,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            Background = Surface
        };
        var openPage = CreatePanelButton("Open itch.io page", () =>
        {
            try
            {
                Process.Start(new ProcessStartInfo(updates.ProjectPage.AbsoluteUri) { UseShellExecute = true })?.Dispose();
            }
            catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or NotSupportedException)
            {
                status.Text = $"Open {updates.ProjectPage.AbsoluteUri} in your browser.";
            }
        });
        openPage.IsVisible = false;
        var close = CreatePanelButton("Close", dialog.Close);
        dialog.Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 14,
            Children = { status, CommandGroup(openPage, close) }
        };
        dialog.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Escape) return;
            e.Handled = true;
            dialog.Close();
        };

        using var cancellation = new CancellationTokenSource();
        dialog.Closed += (_, _) => cancellation.Cancel();
        var dismissed = dialog.ShowDialog(this);
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(8), MaxResponseContentBufferSize = 16 * 1024 };
        try
        {
            var available = await updates.CheckAsync(client, installed, cancellation.Token);
            if (available == null)
                status.Text = $"CopperScreen {installedLabel} is up to date.";
            else
            {
                status.Text = $"CopperScreen {available} is available. You have {installedLabel}.";
                openPage.IsVisible = true;
            }
        }
        catch (Exception ex) when (ex is HttpRequestException or JsonException or InvalidDataException or OperationCanceledException)
        {
            if (!cancellation.IsCancellationRequested)
            {
                status.Text = "Couldn’t check for updates. Try again or check the CopperScreen page on itch.io.";
                openPage.IsVisible = true;
            }
        }
        await dismissed;
    }
}
