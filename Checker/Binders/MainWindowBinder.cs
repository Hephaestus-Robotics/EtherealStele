using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EtherealStele;

namespace Checker.Binders;

public partial class MainWindowBinder : BinderBase
{
    private WalletLicenseProof? _proof;
    [ObservableProperty]
    private string _statusMessage = "Load a proof exported by Wallet.";
    public string RpcUrl { get; set; } = "http://127.0.0.1:8545";
    [ObservableProperty] private string _chainId = string.Empty;
    [ObservableProperty] private string _contractAddress = string.Empty;
    [ObservableProperty] private string _tokenId = string.Empty;
    public string DelegateKeystorePath { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "EtherealStele", "Wallet", "owner.keystore.json.delegate");
    [ObservableProperty] private string _keystorePassword = string.Empty;
    public string OutputFolder { get; set; } = string.Empty;
    [ObservableProperty] private string _loadedFromText = string.Empty;
    [ObservableProperty] private string _resultTitle = string.Empty;
    [ObservableProperty] private string _resultDetail = string.Empty;
    [ObservableProperty] private string _checkedOnChainText = string.Empty;
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DecryptCommand))]
    private string _containerPath = string.Empty;
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(VerifyCommand))]
    [NotifyCanExecuteChangedFor(nameof(DecryptCommand))]
    private bool _isBusy;
    [ObservableProperty] private bool _isValid;
    [ObservableProperty] private bool _isInvalid;
    [ObservableProperty] private bool _hasResult;
    public bool IsAssetProduct => _proof?.WrappedKey is { Length: > 0 };

    public ObservableCollection<CheckStepBinder> Steps { get; } = new();
    public ObservableCollection<string> ExtractedFiles { get; } = new();

    public async Task LoadFromWalletAsync(Func<Task<(Stream Stream, string Name)?>> openSource)
    {
        await RunAsync(async () =>
        {
            if (await openSource() is not { } source)
                return;

            await using var stream = source.Stream;
            var proof = await WalletLicenseProof.ReadAsync(stream);
            _proof = proof;
            ContainerPath = string.Empty;
            ExtractedFiles.Clear();
            OnPropertyChanged(nameof(IsAssetProduct));
            ChainId = proof.License.ChainId.ToString(CultureInfo.InvariantCulture);
            ContractAddress = proof.License.Contract;
            TokenId = proof.License.TokenId.ToString(CultureInfo.InvariantCulture);
            LoadedFromText = source.Name;
            ClearResult();
            StatusMessage = "Proof loaded. Unlock the local delegate keystore to verify.";
        });
    }

    private bool CanVerify() => !IsBusy && _proof is not null;

    [RelayCommand(CanExecute = nameof(CanVerify))]
    private Task VerifyAsync() => RunAsync(async () =>
    {
        await VerifyProofAsync();
    });

    private async Task<(VerificationResult Result, SteleClient Client, DelegateKeyStore Keys)> VerifyProofAsync()
    {
        var proof = _proof ?? throw new InvalidOperationException("Load a Wallet proof first.");
        ClearResult();
        ArgumentException.ThrowIfNullOrWhiteSpace(DelegateKeystorePath);
        var keys = new DelegateKeyStore(DelegateKeystorePath.Trim(), KeystorePassword);
        var signer = keys.OpenSigner();
        if (signer.Address != new EthAddress(proof.Binding.Leaf.Device))
            throw new InvalidOperationException("This delegate keystore belongs to a different device than the binding.");

        var client = SteleClient.Create(new SteleOptions { RpcUrl = RpcUrl.Trim(), ChainId = proof.License.ChainId });
        var challenge = client.Verifier.CreateChallenge(proof.License);
        var response = signer.Sign(challenge, proof.License.ChainId);
        var result = await client.Verifier.VerifyAsync(proof.License, proof.Delegation, proof.Binding,
            proof.Attestation, response);
        IsValid = result.IsValid;
        IsInvalid = !result.IsValid;
        ResultTitle = result.IsValid ? "License verified" : "License denied";
        ResultDetail = result.IsValid ? "The Wallet proof and device challenge passed." : result.Failure switch
        {
            VerificationFailure.NotOwner => "The NFT no longer belongs to the owner in this proof.",
            VerificationFailure.AttestationExpired => "Renew the attestation in Wallet and export a fresh proof.",
            VerificationFailure.DelegationExpired => "Sign a new delegation in Wallet and renew the attestation.",
            _ => $"Verification failed: {result.Failure}."
        };
        CheckedOnChainText = result.CheckedOnChain ? "Ownership checked on-chain."
            : result.IsValid ? "Offline: accepted using the current attestation." : "Ownership check did not complete.";
        Steps.Add(new CheckStepBinder(1, "License verification", ResultDetail,
            result.IsValid, !result.IsValid, result.IsValid ? "Passed" : result.Failure.ToString()));
        HasResult = true;
        StatusMessage = ResultTitle;
        return (result, client, keys);
    }

    private bool CanDecrypt() => !IsBusy && IsAssetProduct && !string.IsNullOrWhiteSpace(ContainerPath);

    [RelayCommand(CanExecute = nameof(CanDecrypt))]
    private Task DecryptAsync() => RunAsync(async () =>
    {
        var proof = _proof ?? throw new InvalidOperationException("Load a Wallet asset proof first.");
        var wrapped = proof.WrappedKey ?? throw new InvalidOperationException("This proof has no wrapped asset key.");
        ArgumentException.ThrowIfNullOrWhiteSpace(OutputFolder);
        var outputDirectory = Path.GetFullPath(OutputFolder);
        if (!Directory.Exists(outputDirectory))
            throw new DirectoryNotFoundException("Enter an existing output folder.");

        var containerPath = ContainerPath;
        var (result, client, keys) = await VerifyProofAsync();
        if (!result.IsValid)
            return;
        if (!result.CheckedOnChain)
            throw new InvalidOperationException("Connect to the chain before decrypting so Checker can confirm the asset.");

        var license = await client.Query.GetLicenseAsync(proof.License);
        if (license.Owner != new EthAddress(proof.Delegation.Message.Owner))
            throw new InvalidOperationException("The NFT changed owners before decryption.");
        var contract = new EthAddress(proof.License.Contract);
        var product = await client.Query.GetProductAsync(contract, license.ProductId);
        if (product.Kind != ProductKind.Asset || product.ContentKeyHash is not { } commitment)
            throw new InvalidOperationException("The licensed product has no registered asset key.");

        await using var input = File.OpenRead(containerPath);
        var container = await AssetContainer.ReadAsync(input);
        if (container.Header.ChainId != proof.License.ChainId || container.Header.Contract != contract ||
            container.Header.ProductId != product.Id ||
            new Hash32(Convert.ToHexStringLower(container.Header.ContentKeyHash)) != commitment)
            throw new InvalidOperationException("This encrypted bundle does not match the licensed on-chain product.");

        var key = new EciesKeyWrapper(keys).Unwrap(new WrappedContentKey(wrapped));
        try
        {
            var zip = await Task.Run(() => client.AssetDecryptor.Decrypt(container, key));
            try
            {
                var output = Path.Combine(outputDirectory,
                    Path.GetFileNameWithoutExtension(containerPath) + ".decrypted.zip");
                await using (var file = new FileStream(output, FileMode.CreateNew, FileAccess.Write))
                    await file.WriteAsync(zip);
                ExtractedFiles.Add(output);
                StatusMessage = "Asset verified and ZIP saved.";
            }
            finally
            {
                CryptographicOperations.ZeroMemory(zip);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(key);
        }
    });

    private void ClearResult()
    {
        HasResult = false;
        IsValid = false;
        IsInvalid = false;
        Steps.Clear();
    }

    private async Task RunAsync(Func<Task> action)
    {
        if (IsBusy)
            return;
        IsBusy = true;
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            StatusMessage = ex.Message;
        }
        finally
        {
            KeystorePassword = string.Empty;
            IsBusy = false;
        }
    }

}

public sealed record CheckStepBinder(int Number, string Title, string Explanation,
    bool IsPassed, bool IsFailed, string StateText);
