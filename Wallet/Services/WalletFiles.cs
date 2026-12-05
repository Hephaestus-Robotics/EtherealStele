using System;
using System.IO;
using System.Text.Json;

namespace Wallet.Services;

// Stores the wallet's network and smart contract configuration.
public sealed class WalletSettings
{
    public string RpcUrl { get; set; } = "http://127.0.0.1:8545";
    public string ChainId { get; set; } = "31337";
    public string Contract { get; set; } = "";
}

// Manages wallet file locations and persistent wallet settings.
public sealed class WalletFiles
{
    private readonly string _dir = Path.Combine
    (
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "EtherealStele", "Wallet"
    );

    public string OwnerKeystorePath => Path.Combine(
        _dir, "owner.keystore.json"
    );

    public string DelegateKeystorePath => Path.Combine(_dir, "delegate.keystore.json");
    private string SettingsPath => Path.Combine(_dir, "settings.json");

    public bool HasKeystore => File.Exists(OwnerKeystorePath) && File.Exists(DelegateKeystorePath);

    // Loads wallet settings from disk or returns default settings if loading doesn't work.
    public WalletSettings LoadSettings()
    {
        try
        {
            return JsonSerializer.Deserialize<WalletSettings>(File.ReadAllText(SettingsPath)) ?? new();
        }
        catch
        {
            return new();
        }
    }

    // Saves the wallet settings to the application data directory.
    public void SaveSettings(WalletSettings s)
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(s));
    }
}

