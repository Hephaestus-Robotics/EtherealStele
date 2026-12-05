using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.Input;
using EtherealStele;

namespace Minter.Binders;

public partial class MainWindowBinder : BinderBase
{
    // Preview bindings keep unfinished workflows disabled until their services are wired.
    private static readonly IRelayCommand Unavailable = new RelayCommand(() => { }, () => false);

    public string StatusMessage => "Workflow wiring is in progress.";
    public string RpcUrl { get; set; } = "http://127.0.0.1:8545";
    public string ChainId { get; set; } = "31337";
    public string KeystorePath { get; set; } = string.Empty;
    public string KeystorePassword { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string ProductSymbol { get; set; } = string.Empty;
    public string RecipientAddress { get; set; } = string.Empty;
    public string RecipientDelegateKey { get; set; } = string.Empty;
    public string DeveloperAddress => string.Empty;
    public string ZipPath => string.Empty;
    public string ContainerPath => string.Empty;
    public string ContentKeyHash => string.Empty;
    public string ContractAddress => string.Empty;
    public bool IsBusy => false;
    public bool IsConnected => false;
    public bool IsDeployed => false;

    public ProductKind[] ProductKinds { get; } = Enum.GetValues<ProductKind>();
    private ProductKind _selectedKind;
    public ProductKind SelectedKind
    {
        get => _selectedKind;
        set
        {
            if (SetProperty(ref _selectedKind, value))
                OnPropertyChanged(nameof(IsAssetProduct));
        }
    }
    public bool IsAssetProduct => SelectedKind == ProductKind.Asset;
    public IReadOnlyList<MintedTokenBinder> MintedTokens { get; } = Array.Empty<MintedTokenBinder>();

    public IRelayCommand ConnectCommand => Unavailable;
    public IRelayCommand BrowseZipCommand => Unavailable;
    public IRelayCommand PackageAssetCommand => Unavailable;
    public IRelayCommand DeployCommand => Unavailable;
    public IRelayCommand MintCommand => Unavailable;
}

public sealed record MintedTokenBinder(string TokenId, string Owner, string TransactionHash, string WrappedKeyPath)
{
    public bool HasWrappedKey => !string.IsNullOrEmpty(WrappedKeyPath);
}
