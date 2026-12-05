using System;
using System.Collections.Generic;
using CommunityToolkit.Mvvm.Input;

namespace Checker.Binders;

public partial class MainWindowBinder : BinderBase
{
    // Preview bindings keep unfinished workflows disabled until their services are wired.
    private static readonly IRelayCommand Unavailable = new RelayCommand(() => { }, () => false);

    public string StatusMessage => "Workflow wiring is in progress.";
    public string RpcUrl { get; set; } = "http://127.0.0.1:8545";
    public string ChainId { get; set; } = "31337";
    public string ContractAddress { get; set; } = string.Empty;
    public string TokenId { get; set; } = string.Empty;
    public string OutputFolder { get; set; } = string.Empty;
    public string LoadedFromText => string.Empty;
    public string ResultTitle => string.Empty;
    public string ResultDetail => string.Empty;
    public string CheckedOnChainText => string.Empty;
    public string ContainerPath => string.Empty;
    public bool IsBusy => false;
    public bool IsValid => false;
    public bool IsInvalid => false;
    public bool HasResult => false;
    public bool IsAssetProduct => false;

    public IReadOnlyList<CheckStepBinder> Steps { get; } = Array.Empty<CheckStepBinder>();
    public IReadOnlyList<string> ExtractedFiles { get; } = Array.Empty<string>();

    public IRelayCommand LoadFromWalletCommand => Unavailable;
    public IRelayCommand VerifyCommand => Unavailable;
    public IRelayCommand BrowseContainerCommand => Unavailable;
    public IRelayCommand DecryptCommand => Unavailable;
}

public sealed record CheckStepBinder(int Number, string Title, string Explanation,
    bool IsPassed, bool IsFailed, string StateText);
