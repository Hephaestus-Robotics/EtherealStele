using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Minter.Binders;

namespace Minter.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    private async void BrowseZip(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowBinder binder)
            return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose a ZIP payload",
            FileTypeFilter = [new FilePickerFileType("ZIP archive") { Patterns = ["*.zip"] }]
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
            binder.ZipPath = path;
    }

    private async void ExportCertificate(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowBinder binder)
            return;
        await binder.ExportCertificateAsync(async () =>
        {
            var file = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export license certificate",
                SuggestedFileName = "license-certificate.svg",
                DefaultExtension = "svg"
            });
            return file is null ? null : await file.OpenWriteAsync();
        });
    }
}
