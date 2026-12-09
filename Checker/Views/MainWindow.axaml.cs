using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Checker.Binders;

namespace Checker.Views;

public partial class MainWindow : Window
{
    public MainWindow()
    {
        InitializeComponent();
    }

    private async void LoadFromWallet(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowBinder binder)
            return;

        await binder.LoadFromWalletAsync(async () =>
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = "Open Wallet license proof",
                FileTypeFilter = [new FilePickerFileType("Wallet proof") { Patterns = ["*.json"] }]
            });
            return files.Count == 0 ? null : (await files[0].OpenReadAsync(), files[0].Name);
        });
    }

    private async void BrowseContainer(object? sender, RoutedEventArgs e)
    {
        if (DataContext is not MainWindowBinder binder)
            return;
        var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose an encrypted asset bundle",
            FileTypeFilter = [new FilePickerFileType("EtherealStele bundle") { Patterns = ["*.stele"] }]
        });
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
            binder.ContainerPath = path;
    }
}
