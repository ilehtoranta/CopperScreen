using Avalonia.Controls;
using Avalonia.Platform.Storage;

namespace CopperScreen;

internal sealed partial class MainWindow
{
    private Button _savePicture = null!, _recordVideo = null!;
    private bool _choosingCapture;

    private void ShowRecordingFailure(CopperScreenRuntime source, string message)
        => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (_runtime != source) return;
            ShowDiskFeedback(message, false);
            UpdateToolbarStatus();
        });

    private async Task CaptureAsync(bool video)
    {
        if (_runtime is not { } runtime || _choosingCapture) return;
        _moreButton.Flyout?.Hide();
        _choosingCapture = true;
        try
        {
            CopperScreenCommandResult result;
            if (video && runtime.Recording) result = await runtime.StopRecordingAsync();
            else
            {
                ReleaseInteractiveInput();
                var extension = video ? "mkv" : "png";
                var type = video ? "Matroska video with PCM audio" : "Native PNG picture";
                var file = await StorageProvider.SaveFilePickerAsync(new()
                {
                    Title = video ? "Record emulated video and audio" : "Save native screenshot",
                    SuggestedFileName = $"CopperScreen-{DateTime.Now:yyyyMMdd-HHmmss}.{extension}",
                    DefaultExtension = extension, ShowOverwritePrompt = true,
                    FileTypeChoices = [new FilePickerFileType(type) { Patterns = ["*." + extension] }]
                });
                if (file?.TryGetLocalPath() is not { } path || _runtime != runtime) return;
                result = video ? await runtime.StartRecordingAsync(path, File.Exists(path)) :
                    await runtime.SaveScreenshotAsync(path, File.Exists(path));
            }
            if (_runtime == runtime) ShowDiskFeedback(result.Message, result.Success);
        }
        catch (Exception ex) when (LaunchError(ex)) { ShowDiskFeedback(ex.Message, false); }
        finally { _choosingCapture = false; UpdateToolbarStatus(); }
    }
}
