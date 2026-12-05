using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.Input;

namespace Wallet.Binders;

public partial class MainWindowBinder : BinderBase
{
    // Preview bindings keep unfinished workflows disabled until their services are wired.
    private static readonly IRelayCommand Unavailable = new RelayCommand(() => { }, () => false);

    public string StatusMessage => "Workflow wiring is in progress.";
    public string RpcUrl { get; set; } = "http://127.0.0.1:8545";
    public string ChainId { get; set; } = "31337";
    public string KeystorePath { get; set; } = string.Empty;
    public string KeystorePassword { get; set; } = string.Empty;
    public string NewContractAddress { get; set; } = string.Empty;
    public string NewTokenId { get; set; } = string.Empty;
    public string OwnerAddress => string.Empty;
    public string DelegateAddress => string.Empty;
    public string DelegatePublicKey => string.Empty;
    public string DelegationExpiresText => string.Empty;
    public bool IsBusy => false;
    public bool IsUnlocked => false;
    public bool HasValidDelegation => false;

    public bool IsUsingCachedAttestations => false;
    public decimal? DelegationDays { get; set; } = 7;
    public IReadOnlyList<LicenseRowBinder> Licenses { get; } = Array.Empty<LicenseRowBinder>();

    public IRelayCommand UnlockCommand => Unavailable;
    public IRelayCommand CreateKeystoreCommand => Unavailable;
    public IRelayCommand CopyDelegateKeyCommand => Unavailable;
    public IRelayCommand SignDelegationCommand => Unavailable;
    public IRelayCommand AddLicenseCommand => Unavailable;
    public IRelayCommand BindSelectedCommand => Unavailable;
    public IRelayCommand RenewAttestationsCommand => Unavailable;
    public IRelayCommand ImportWrappedKeyCommand => Unavailable;
    public IRelayCommand ExportForCheckerCommand => Unavailable;
}

public sealed record LicenseRowBinder(string TokenId, string Contract, string Kind, bool OwnerMatches,
    bool IsBound, string BindingText, bool IsAttestationCurrent, string AttestationText, bool HasContentKey)
{
    public bool IsSelected { get; set; }
}
