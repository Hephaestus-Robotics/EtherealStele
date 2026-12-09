using System;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EtherealStele;

namespace Minter.Binders;

public partial class MainWindowBinder : BinderBase
{
    private static readonly ProductId LicenseProductId = new(1);
    private LicenseContract? _contract;
    private LicenseIssuer? _issuer;
    private EthAddress? _deployedContract;
    private BigInteger _connectedChainId;
    private byte[]? _contentKey;
    private LicenseRef? _lastMint;
    private const int MaxZipBytes = 256 * 1024 * 1024;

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

    [ObservableProperty] private string _zipPath = string.Empty;
    [ObservableProperty] private string _containerPath = string.Empty;
    [ObservableProperty] private string _contentKeyHash = string.Empty;
    public bool CanExportCertificate => !IsBusy && _lastMint is not null;
    [ObservableProperty]
    private string _contractAddress = string.Empty;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ConnectCommand))]
    [NotifyCanExecuteChangedFor(nameof(DeployCommand))]
    [NotifyCanExecuteChangedFor(nameof(MintCommand))]
    private bool _isBusy;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeployCommand))]
    [NotifyCanExecuteChangedFor(nameof(MintCommand))]
    private bool _isConnected;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeployCommand))]
    [NotifyCanExecuteChangedFor(nameof(MintCommand))]
    private bool _isDeployed;

    public bool CanEditProduct => _deployedContract is null && !IsBusy;

    partial void OnIsBusyChanged(bool value)
    {
        OnPropertyChanged(nameof(CanEditProduct));
        OnPropertyChanged(nameof(CanExportCertificate));
    }

    public ProductKind[] ProductKinds { get; } = Enum.GetValues<ProductKind>();
    private ProductKind _selectedKind;
    public ProductKind SelectedKind
    {
        get => _selectedKind;
        set
        {
            if (SetProperty(ref _selectedKind, value))
            {
                OnPropertyChanged(nameof(IsAssetProduct));
                DeployCommand.NotifyCanExecuteChanged();
            }
        }
    }
    public bool IsAssetProduct => SelectedKind == ProductKind.Asset;
    public ObservableCollection<MintedTokenBinder> MintedTokens { get; } = new();

    private bool CanConnect() => !IsBusy;

    [RelayCommand(CanExecute = nameof(CanConnect))]
    private async Task ConnectAsync()
    {
        IsBusy = true;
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
            var chain = ChainClient.FromKeystore(RpcUrl, expectedChainId, owner);
            var actualChainId = await chain.GetChainIdAsync();

            if (actualChainId != expectedChainId)
                throw new WrongChainException(
                    $"Expected chain {expectedChainId}, but the RPC reports {actualChainId}.");

            _contract = new LicenseContract(chain);
            _issuer = new LicenseIssuer(_contract);
            _connectedChainId = actualChainId;
            _deployedContract = null;
            if (_contentKey is not null)
                CryptographicOperations.ZeroMemory(_contentKey);
            _contentKey = null;
            _lastMint = null;
            ContainerPath = string.Empty;
            ContentKeyHash = string.Empty;
            ContractAddress = string.Empty;
            IsDeployed = false;
            MintedTokens.Clear();
            DeveloperAddress = owner.Address.Value;
            IsConnected = true;
            StatusMessage = $"Connected to chain {actualChainId}.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Connection failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanDeploy() => IsConnected && !IsBusy && !IsDeployed;

    [RelayCommand(CanExecute = nameof(CanDeploy))]
    private async Task DeployAsync()
    {
        if (!CanDeploy() || _contract is not { } contract)
            return;

        IsBusy = true;
        try
        {
            if (IsAssetProduct && _contentKey is null)
                ArgumentException.ThrowIfNullOrWhiteSpace(ZipPath);

            var retryingRegistration = _deployedContract is not null;
            if (!retryingRegistration)
            {
                StatusMessage = "Deploying license contract...";
                _deployedContract = await contract.DeployAsync(ProductName.Trim(), ProductSymbol.Trim());
                ContractAddress = _deployedContract.Value.Value;
            }

            if (IsAssetProduct && _contentKey is null)
                await PackageAssetAsync(_deployedContract!.Value);

            Hash32? commitment = IsAssetProduct ? new Hash32(ContentKeyHash) : null;
            StatusMessage = "Registering product...";
            // A confirmed registration may outlast a previous receipt timeout.
            ProductInfo? existingProduct = null;
            if (retryingRegistration)
            {
                try
                {
                    existingProduct = await contract.GetProductAsync(_deployedContract!.Value, LicenseProductId);
                }
                catch (TransactionRevertedException)
                {
                    // An unregistered product reverts on lookup.
                }
            }

            if (existingProduct is null)
            {
                await contract.RegisterProductAsync(_deployedContract!.Value,
                    new ProductInfo(LicenseProductId, SelectedKind, commitment));
            }
            else if (existingProduct.Kind != SelectedKind || existingProduct.ContentKeyHash != commitment)
            {
                throw new InvalidOperationException("Product 1 already exists with a different configuration.");
            }

            IsDeployed = true;
            StatusMessage = "Product 1 registered. Open the Mint tab to issue a license.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Deployment or registration failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task PackageAssetAsync(EthAddress contract)
    {
        StatusMessage = "Encrypting asset ZIP...";
        var path = Path.GetFullPath(ZipPath);
        await using var zip = File.OpenRead(path);
        if (zip.Length > MaxZipBytes)
            throw new InvalidOperationException("Choose a ZIP no larger than 256 MiB.");
        var payload = new byte[(int)zip.Length];
        await zip.ReadExactlyAsync(payload);
        var key = ContentKeys.Generate();
        try
        {
            var asset = await Task.Run(() => new AssetPackager().Package(_connectedChainId, contract,
                LicenseProductId, payload, key));
            var output = path + "." + contract.Value + ".stele";
            await using (var file = new FileStream(output, FileMode.CreateNew, FileAccess.Write))
                await asset.WriteAsync(file);
            ContainerPath = output;
            ContentKeyHash = "0x" + Convert.ToHexStringLower(asset.Header.ContentKeyHash);
            _contentKey = key;
        }
        finally
        {
            if (_contentKey is null)
                CryptographicOperations.ZeroMemory(key);
            CryptographicOperations.ZeroMemory(payload);
        }
    }

    private bool CanMint() => IsConnected && IsDeployed && !IsBusy;

    [RelayCommand(CanExecute = nameof(CanMint))]
    private async Task MintAsync()
    {
        if (!CanMint() || _issuer is not { } issuer || _deployedContract is not { } contract)
            return;

        IsBusy = true;
        StatusMessage = "Minting license...";
        try
        {
            var recipient = new EthAddress(RecipientAddress.Trim());
            var wrappedKeyPath = string.Empty;
            if (IsAssetProduct)
            {
                var publicKey = RecipientDelegateKey.Trim();
                if (publicKey.StartsWith("0x", StringComparison.OrdinalIgnoreCase))
                    publicKey = publicKey[2..];
                var wrapped = new EciesKeyWrapper().Wrap(_contentKey!, Convert.FromHexString(publicKey));
                wrappedKeyPath = ContainerPath + "." + Guid.NewGuid().ToString("N") + ".wrapped-key";
                await using var file = new FileStream(wrappedKeyPath, FileMode.CreateNew, FileAccess.Write);
                await file.WriteAsync(wrapped.Payload);
            }

            var result = await issuer.MintAsync(contract, new MintRequest(LicenseProductId, recipient));
            var tokenId = result.License.TokenId.ToString(CultureInfo.InvariantCulture);
            _lastMint = result.License;
            MintedTokens.Add(new MintedTokenBinder(tokenId, recipient.Value, result.TransactionHash.Value, wrappedKeyPath));
            StatusMessage = $"Minted license #{tokenId}.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Mint failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task ExportCertificateAsync(Func<Task<Stream?>> openDestination)
    {
        if (!CanExportCertificate || _lastMint is not { } license || _contract is not { } contract)
            return;
        IsBusy = true;
        try
        {
            var info = await contract.GetLicenseAsync(license);
            var product = await contract.GetProductAsync(new EthAddress(license.Contract), info.ProductId);
            var template = new CertificateTemplate("""
                <svg xmlns="http://www.w3.org/2000/svg" width="800" height="220">
                  <rect width="800" height="220" fill="#102f2c"/>
                  <g fill="white" font-family="sans-serif">
                    <text x="28" y="48" font-size="26">EtherealStele {{productKind}} certificate</text>
                    <text x="28" y="96" font-size="18">{{licenseId}}</text>
                    <text x="28" y="136" font-size="16">Token {{tokenId}} on chain {{chainId}}</text>
                    <text x="28" y="176" font-size="16">Owner {{owner}}</text>
                  </g>
                </svg>
                """);
            var svg = new SvgCertificateRenderer().Render(template,
                new CertificateData(LicenseIds.Create(license), info, product));
            await using var destination = await openDestination();
            if (destination is null)
                return;
            if (destination.CanSeek)
                destination.SetLength(0);
            await destination.WriteAsync(Encoding.UTF8.GetBytes(svg));
            StatusMessage = "Certificate exported.";
        }
        catch (Exception ex)
        {
            StatusMessage = $"Certificate export failed: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }
}

public sealed record MintedTokenBinder(string TokenId, string Owner, string TransactionHash, string WrappedKeyPath)
{
    public bool HasWrappedKey => !string.IsNullOrEmpty(WrappedKeyPath);
}
