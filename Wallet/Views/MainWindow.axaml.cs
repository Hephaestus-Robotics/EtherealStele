using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Wallet.Binders;

namespace Wallet.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    private async void ExportForChecker(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowBinder binder)
            return;

        await binder.ExportForCheckerAsync(async () =>
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export Wallet license proof",
                SuggestedFileName = "license-proof.json",
                DefaultExtension = "json"
            });
            return file is null ? null : await file.OpenWriteAsync();
        });
    }

    private async void CopyDelegateKey(object? sender, RoutedEventArgs e)
    {
        if (DataContext is MainWindowBinder binder && Clipboard is { } clipboard)
            await clipboard.SetTextAsync(binder.DelegatePublicKey);
    }

    private async void ImportWrappedKey(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowBinder binder)
            return;
        await binder.ImportWrappedKeyAsync(async () =>
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Import wrapped asset key",
                FileTypeFilter = [new FilePickerFileType("Wrapped key") { Patterns = ["*.wrapped-key"] }]
            });
            return files.Count == 0 ? null : await files[0].OpenReadAsync();
        });
    }
}
