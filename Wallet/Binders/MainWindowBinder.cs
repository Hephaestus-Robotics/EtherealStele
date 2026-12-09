using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Security.Cryptography;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using EtherealStele;
using Wallet.Services;

namespace Wallet.Binders;

public partial class MainWindowBinder : BinderBase
{
    private SteleClient? _client;
    private KeystoreOwnerSigner? _owner;
    private DelegateKeyStore? _delegateKeys;
    private ISteleSigner? _delegate;
    private Signed<Delegation>? _delegation;
    private BigInteger _chainId;

    [ObservableProperty]
    private string _statusMessage = "Create or unlock an owner keystore.";

    public string RpcUrl { get; set; } = "http://127.0.0.1:8545";
    public string ChainId { get; set; } = "31337";
    public string KeystorePath { get; set; } = new WalletFiles().OwnerKeystorePath;
    [ObservableProperty]
    private string _keystorePassword = string.Empty;
    public string NewContractAddress { get; set; } = string.Empty;
    public string NewTokenId { get; set; } = string.Empty;
    public string OwnerAddress => _owner?.Address.Value ?? string.Empty;
    public string DelegateAddress => _delegate?.Address.Value ?? string.Empty;
    [ObservableProperty]
    private string _delegatePublicKey = string.Empty;
    [ObservableProperty]
    private string _delegationExpiresText = string.Empty;
    [ObservableProperty]
    private bool _isBusy;
    public bool IsUnlocked => _owner is not null;
    public bool HasValidDelegation => _delegation is { } delegation &&
        delegation.Message.ExpiresAt > (ulong)DateTimeOffset.UtcNow.ToUnixTimeSeconds();

    public bool IsUsingCachedAttestations => false;
    public decimal? DelegationDays { get; set; } = 7;
    public ObservableCollection<LicenseRowBinder> Licenses { get; } = new();

    private bool IsIdle() => !IsBusy;
    partial void OnIsBusyChanged(bool value)
    {
        UnlockCommand.NotifyCanExecuteChanged();
        CreateKeystoreCommand.NotifyCanExecuteChanged();
        SignDelegationCommand.NotifyCanExecuteChanged();
        AddLicenseCommand.NotifyCanExecuteChanged();
        BindSelectedCommand.NotifyCanExecuteChanged();
        RenewAttestationsCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(HasValidDelegation));
    }

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task UnlockAsync() => OpenWalletAsync(create: false);

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task CreateKeystoreAsync() => OpenWalletAsync(create: true);

    private Task OpenWalletAsync(bool create) => RunAsync(async () =>
    {
        var chainId = ParseUnsigned(ChainId, "chain ID");
        if (chainId.IsZero)
            throw new ArgumentException("Chain ID must be positive.");

        ArgumentException.ThrowIfNullOrWhiteSpace(KeystorePath);
        var path = Path.GetFullPath(KeystorePath.Trim());
        var password = KeystorePassword;
        var client = SteleClient.Create(new SteleOptions { RpcUrl = RpcUrl.Trim(), ChainId = chainId });
        var actualChain = await client.Chain.GetChainIdAsync();
        if (actualChain != chainId)
            throw new WrongChainException($"Expected chain {chainId}, but the RPC reports {actualChain}.");

        var owner = create ? KeystoreOwnerSigner.Create(path, password) : new KeystoreOwnerSigner(path, password);
        var delegateKeys = new DelegateKeyStore(path + ".delegate", password);
        var signer = delegateKeys.GetOrCreateSigner();
        var publicKey = Convert.ToHexStringLower(delegateKeys.GetPublicKey().Span);

        _client = client;
        _chainId = chainId;
        _owner = owner;
        _delegateKeys = delegateKeys;
        _delegate = signer;
        _delegation = null;
        Licenses.Clear();
        DelegatePublicKey = "0x" + publicKey;
        DelegationExpiresText = string.Empty;
        KeystorePassword = string.Empty;
        OnPropertyChanged(nameof(OwnerAddress));
        OnPropertyChanged(nameof(DelegateAddress));
        OnPropertyChanged(nameof(IsUnlocked));
        StatusMessage = "Wallet unlocked. Sign a delegation to manage licenses.";
    });

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task SignDelegationAsync() => RunAsync(() =>
    {
        if (_client is null || _owner is null || _delegate is null || _delegateKeys is null)
            throw new InvalidOperationException("Unlock a wallet first.");
        if (DelegationDays is not (>= 1 and <= 365))
            throw new ArgumentException("Enter a delegation lifetime from 1 to 365 days.");

        var now = DateTimeOffset.UtcNow;
        var expires = now.AddDays((double)DelegationDays.Value);
        var delegation = _client.Delegations.Create(_owner.Address, _delegate.Address, _delegateKeys.GetPublicKey(), now, expires);
        _delegation = _client.Delegations.Sign(delegation, _chainId, _owner);
        DelegationExpiresText = $"Valid until {expires:u}";
        StatusMessage = "Delegation signed. Open Licenses to add a token.";
        return Task.CompletedTask;
    });

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task AddLicenseAsync() => RunAsync(async () =>
    {
        RequireDelegation();
        var contract = new EthAddress(NewContractAddress.Trim());
        var tokenId = ParseUnsigned(NewTokenId, "token ID");
        var reference = new LicenseRef(_chainId, contract.Value, tokenId);
        if (Licenses.Any(row => ReferenceFor(row) == reference))
            throw new InvalidOperationException("That license is already in Wallet.");

        var license = await _client!.Query.GetLicenseAsync(reference);
        if (license.Owner != _owner!.Address)
            throw new InvalidOperationException("The unlocked owner does not own this token.");

        var product = await _client.Query.GetProductAsync(contract, license.ProductId);
        Licenses.Add(new LicenseRowBinder(tokenId.ToString(CultureInfo.InvariantCulture), contract.Value,
            product.Kind.ToString(), true, false, "Unbound", false, "No attestation", false));
        StatusMessage = "License added. Select it to bind it to this computer.";
    });

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task BindSelectedAsync() => RunAsync(async () =>
    {
        RequireDelegation();
        var selected = await GetOwnedSelectionAsync();
        var leaves = selected.Select(item => new BindingLeaf
        {
            ChainId = _chainId,
            Contract = item.Reference.Contract,
            TokenId = item.Reference.TokenId,
            Device = _delegate!.Address.Value,
            Sequence = Licenses[item.Index].Binding is { } previous ? checked(previous.Leaf.Sequence + 1) : 1
        }).ToArray();

        var bindings = _client!.Bindings.Bind(leaves, _chainId, _owner!);
        ApplyAttestations(selected, bindings);
        StatusMessage = $"Bound {bindings.Count} license(s) with one owner signature.";
    });

    [RelayCommand(CanExecute = nameof(IsIdle))]
    private Task RenewAttestationsAsync() => RunAsync(async () =>
    {
        RequireDelegation();
        var selected = await GetOwnedSelectionAsync();
        var bindings = selected.Select(item => Licenses[item.Index].Binding ??
            throw new InvalidOperationException("Bind every selected license before renewing.")).ToArray();
        ApplyAttestations(selected, bindings);
        StatusMessage = $"Renewed {bindings.Length} attestation(s).";
    });

    private void ApplyAttestations((int Index, LicenseRef Reference)[] selected, IReadOnlyList<DeviceBinding> bindings)
    {
        RequireDelegation();
        var remaining = DateTimeOffset.FromUnixTimeSeconds((long)_delegation!.Message.ExpiresAt) - DateTimeOffset.UtcNow;
        var lifetime = remaining < AttestationIssuer.DefaultLifetime ? remaining : AttestationIssuer.DefaultLifetime;
        var attestations = bindings.Select(binding =>
            _client!.Attestations.Issue(binding, _owner!.Address.Value, _delegate!, lifetime)).ToArray();
        for (var i = 0; i < selected.Length; i++)
        {
            var index = selected[i].Index;
            var expiry = DateTimeOffset.FromUnixTimeSeconds((long)attestations[i].Message.ExpiresAt);
            Licenses[index] = Licenses[index] with
            {
                Binding = bindings[i], Attestation = attestations[i], OwnerMatches = true,
                IsBound = true, BindingText = "Bound", IsAttestationCurrent = true,
                AttestationText = $"Expires {expiry:u}"
            };
        }
    }

    private async Task<(int Index, LicenseRef Reference)[]> GetOwnedSelectionAsync()
    {
        var selected = Licenses.Select((row, index) => (row, index)).Where(item => item.row.IsSelected)
            .Select(item => (Index: item.index, Reference: ReferenceFor(item.row))).ToArray();
        if (selected.Length == 0)
            throw new InvalidOperationException("Select at least one license.");

        foreach (var item in selected)
        {
            if (await _client!.Contract.GetOwnerAsync(item.Reference) != _owner!.Address)
            {
                Licenses[item.Index] = Licenses[item.Index] with { OwnerMatches = false };
                throw new InvalidOperationException($"Token {item.Reference.TokenId} belongs to a different owner.");
            }
        }

        return selected;
    }

    private LicenseRef ReferenceFor(LicenseRowBinder row) =>
        new(_chainId, row.Contract, BigInteger.Parse(row.TokenId, CultureInfo.InvariantCulture));

    private void RequireDelegation()
    {
        if (!HasValidDelegation)
            throw new InvalidOperationException("Sign a current delegation first.");
    }

    private static BigInteger ParseUnsigned(string text, string label) =>
        BigInteger.TryParse(text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out var value) &&
        value.Sign >= 0 && value.GetBitLength() <= 256
            ? value : throw new ArgumentException($"Enter a valid {label}.");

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
            IsBusy = false;
        }
    }

    public async Task ImportWrappedKeyAsync(Func<Task<Stream?>> openSource)
    {
        await RunAsync(async () =>
        {
            RequireDelegation();
            var selected = await GetOwnedSelectionAsync();
            if (selected.Length != 1 || Licenses[selected[0].Index].Kind != nameof(ProductKind.Asset))
                throw new InvalidOperationException("Select exactly one asset license to import its key.");

            var (index, reference) = selected[0];
            var license = await _client!.Query.GetLicenseAsync(reference);
            var product = await _client.Query.GetProductAsync(new EthAddress(reference.Contract), license.ProductId);
            if (license.Owner != _owner!.Address || product.Kind != ProductKind.Asset ||
                product.ContentKeyHash is not { } commitment)
                throw new InvalidOperationException("This Wallet must own an asset license with a registered key hash.");

            await using var source = await openSource();
            if (source is null)
                return;
            // Version 1 envelopes are currently 126 bytes. Bound reads before parsing untrusted files.
            var bytes = new byte[1024];
            var count = await source.ReadAtLeastAsync(bytes, bytes.Length, false);
            if (count == bytes.Length)
                throw new FormatException("Wrapped key file is too large.");
            var envelope = bytes[..count];
            var key = new EciesKeyWrapper(_delegateKeys!).Unwrap(new WrappedContentKey(envelope));
            try
            {
                if (new Hash32(Convert.ToHexStringLower(ContentKeys.Hash(key))) != commitment)
                    throw new InvalidOperationException("The wrapped key does not match this asset's on-chain key hash.");
            }
            finally
            {
                CryptographicOperations.ZeroMemory(key);
            }

            Licenses[index] = Licenses[index] with { HasContentKey = true, WrappedKey = envelope };
            StatusMessage = "Wrapped asset key imported. Export the bound license for Checker.";
        });
    }

    public async Task ExportForCheckerAsync(Func<Task<Stream?>> openDestination)
    {
        await RunAsync(async () =>
        {
            RequireDelegation();
            var selected = Licenses.Where(row => row.IsSelected).ToArray();
            if (selected is not [{ Binding: { } binding, Attestation: { } attestation } row])
                throw new InvalidOperationException("Select exactly one bound license to export.");
            if (attestation.Message.ExpiresAt <= (ulong)DateTimeOffset.UtcNow.ToUnixTimeSeconds() ||
                attestation.Message.IssuedAt < _delegation!.Message.IssuedAt)
                throw new InvalidOperationException("Renew the license attestation before exporting.");

            var proof = new WalletLicenseProof(WalletLicenseProof.CurrentVersion, ReferenceFor(row),
                _delegation, binding, attestation, row.WrappedKey);
            await using var destination = await openDestination();
            if (destination is null)
                return;
            if (destination.CanSeek)
                destination.SetLength(0);
            await proof.WriteAsync(destination);
            StatusMessage = "License proof exported. Use the local delegate keystore in Checker.";
        });
    }
}

public sealed record LicenseRowBinder(string TokenId, string Contract, string Kind, bool OwnerMatches,
    bool IsBound, string BindingText, bool IsAttestationCurrent, string AttestationText, bool HasContentKey)
{
    public bool IsSelected { get; set; }
    public DeviceBinding? Binding { get; init; }
    public Signed<BindingAttestation>? Attestation { get; init; }
    public byte[]? WrappedKey { get; init; }
}
