// Copyright (C) 2026 Ilkka Lehtoranta. SPDX-License-Identifier: MIT
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;

namespace CopperScreen;

internal sealed partial class MainWindow
{
    private Button _quickSave = null!, _quickLoad = null!, _stateSlots = null!;
    private bool _stateBusy, _stateShortcutDown;

    private async Task UseStateSlotAsync(int slot, bool load)
    {
        if (_stateBusy || _runtime is not { } runtime ||
            runtime.StateDirectory(_recentSession.DataDirectory) is not { } directory) return;
        _moreButton.Flyout?.Hide();
        _stateBusy = true;
        try
        {
            var result = load ? await runtime.LoadSlotAsync(directory, slot) : await runtime.SaveSlotAsync(directory, slot);
            if (_runtime != runtime) return;
            if (load && result.Success)
            {
                ClearDebuggerStopBaseline();
                _latestState = result.State;
                SyncDiskSettings(result.State);
            }
            ShowDiskFeedback(result.Message, result.Success);
        }
        catch (Exception ex) when (LaunchError(ex)) { ShowDiskFeedback(ex.Message, false); }
        finally { _stateBusy = false; UpdateToolbarStatus(); }
    }

    private async Task ShowStateSlotsAsync()
    {
        if (_stateBusy || _runtime is not { } runtime ||
            runtime.StateDirectory(_recentSession.DataDirectory) is not { } directory) return;
        _moreButton.Flyout?.Hide();
        ReleaseInteractiveInput();
        var dialog = new Window
        {
            Title = "Save states", Width = 554, Height = 620, MinWidth = 490, MinHeight = 330,
            WindowStartupLocation = WindowStartupLocation.CenterOwner, Background = Surface
        };
        var body = new StackPanel { Margin = new Thickness(18), Spacing = 12 };
        body.Children.Add(SectionLabel("Save states"));
        body.Children.Add(SettingsNote("Ctrl+F5 saves the quick slot. Ctrl+F9 loads it. Loading keeps your current session in Previous, including unsaved disk changes."));
        var previews = new List<Bitmap>();
        try
        {
            foreach (var slot in new[] { 0, 1, 2, 3, 4, 5, -1 })
            {
                var name = slot switch { 0 => "Quick", -1 => "Previous", _ => $"Slot {slot}" };
                var path = CopperScreenRuntime.SlotPath(directory, slot);
                var thumb = new Image { Width = 104, Height = 65, Stretch = Stretch.Uniform };
                var detail = "Empty";
                var available = false;
                if (File.Exists(path))
                {
                    try
                    {
                        CopperScreenAtomicFile.ValidateDestination(path);
                        using var stream = File.OpenRead(path);
                        var preview = CopperScreenSlotPreview.Read(stream);
                        detail = $"{preview.Saved.LocalDateTime:g} · {preview.Field:N0} fields";
                        using var png = new MemoryStream();
                        CopperScreenPng.Encode(png, preview.Pixels, CopperScreenSlotPreview.Width, CopperScreenSlotPreview.Height);
                        png.Position = 0;
                        var bitmap = new Bitmap(png);
                        previews.Add(bitmap);
                        thumb.Source = bitmap;
                        available = true;
                    }
                    catch (Exception ex) when (ex is IOException or InvalidDataException or ArgumentException or UnauthorizedAccessException)
                    {
                        detail = "Unavailable";
                        ToolTip.SetTip(thumb, ex.Message);
                    }
                }
                var row = new Grid { ColumnDefinitions = new("116,*,Auto,Auto") };
                row.Children.Add(thumb);
                var description = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 3 };
                description.Children.Add(new TextBlock { Text = name, FontWeight = FontWeight.SemiBold });
                description.Children.Add(new TextBlock { Text = detail, FontSize = 12, TextWrapping = TextWrapping.Wrap });
                Grid.SetColumn(description, 1);
                row.Children.Add(description);
                void ActionButton(int column, string title, bool load, bool enabled)
                {
                    var button = CreatePanelButton(title, () => dialog.Close((slot, load)));
                    button.IsEnabled = enabled;
                    button.VerticalAlignment = VerticalAlignment.Center;
                    button.Margin = new Thickness(4, 0);
                    AutomationProperties.SetName(button, title + " " + name);
                    Grid.SetColumn(button, column);
                    row.Children.Add(button);
                }
                if (slot >= 0) ActionButton(2, File.Exists(path) ? "Replace" : "Save", false, true);
                ActionButton(3, "Load", true, available);
                body.Children.Add(row);
            }
            body.Children.Add(SettingsNote("After loading, use Save to keep changes made on private disks and WHDLoad save drawers."));
            body.Children.Add(CreatePanelButton("Close", () => dialog.Close()));
            dialog.Content = new ScrollViewer { Content = body };
            dialog.KeyDown += (_, e) => { if (e.Key == Key.Escape) dialog.Close(); };
            var selected = await dialog.ShowDialog<(int Slot, bool Load)?>(this);
            if (selected is { } choice && _runtime == runtime)
                await UseStateSlotAsync(choice.Slot, choice.Load);
        }
        finally { foreach (var bitmap in previews) bitmap.Dispose(); }
    }
}
