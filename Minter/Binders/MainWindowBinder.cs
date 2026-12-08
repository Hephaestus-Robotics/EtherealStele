using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text.Json;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EtherealStele;

namespace Minter.Binders;

public partial class MainWindowBinder : BinderBase
{
    // Preview bindings keep unfinished workflows disabled until their services are wired.
    private static readonly IRelayCommand Unavailable = new RelayCommand(() => { }, () => false);

    [ObservableProperty]
    private string _statusMessage = "Not connected.";

    public string RpcUrl { get; set; } = "http://127.0.0.1:8545";
    public string ChainId { get; set; } = "31337";
    public string KeystorePath { get; set; } = string.Empty;
    public string KeystorePassword { get; set; } = string.Empty;
    public string ProductName { get; set; } = string.Empty;
    public string ProductSymbol { get; set; } = string.Empty;
    public string RecipientAddress { get; set; } = string.Empty;
    public string RecipientDelegateKey { get; set; } = string.Empty;
    [ObservableProperty]
    private string _developerAddress = string.Empty;

    public string ZipPath => string.Empty;
    public string ContainerPath => string.Empty;
    public string ContentKeyHash => string.Empty;
    public string ContractAddress => string.Empty;

    [ObservableProperty]
    private bool _isBusy;

    [ObservableProperty]
    private bool _isConnected;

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

    [RelayCommand]
    private async Task ConnectAsync()
    {
        IsBusy = true;
        IsConnected = false;
        DeveloperAddress = string.Empty;
        StatusMessage = "Connecting...";

        try
        {
            if (!BigInteger.TryParse(ChainId, NumberStyles.None, CultureInfo.InvariantCulture,
                    out var expectedChainId) || expectedChainId <= BigInteger.Zero)
            {
                StatusMessage = "Enter a positive chain ID.";
                return;
            }

            var owner = new KeystoreOwnerSigner(KeystorePath, KeystorePassword);
            IChainClient chain = new ChainClient(RpcUrl, expectedChainId, owner.Address);
            var actualChainId = await chain.GetChainIdAsync();

            if (actualChainId != expectedChainId)
                throw new WrongChainException(
                    $"Expected chain {expectedChainId}, but the RPC reports {actualChainId}.");

            DeveloperAddress = owner.Address.Value;
            IsConnected = true;
            StatusMessage = $"Connected to chain {actualChainId}.";
        }
        catch (Exception ex) when (ex is SteleException or IOException or ArgumentException
                                   or FormatException or JsonException)
        {
            StatusMessage = $"Connection failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public IRelayCommand BrowseZipCommand => Unavailable;
    public IRelayCommand PackageAssetCommand => Unavailable;
    public IRelayCommand DeployCommand => Unavailable;
    public IRelayCommand MintCommand => Unavailable;
}

public sealed record MintedTokenBinder(string TokenId, string Owner, string TransactionHash, string WrappedKeyPath)
{
    public bool HasWrappedKey => !string.IsNullOrEmpty(WrappedKeyPath);
}
