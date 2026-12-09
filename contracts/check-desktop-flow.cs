#:project ../Minter/Minter.csproj
#:project ../Wallet/Wallet.csproj
#:project ../Checker/Checker.csproj
#:property PublishAot=false
using System.IO.Compression;
using System.Net.Http.Json;
using EtherealStele;

var port = args.Length == 0 ? 8545 : int.Parse(args.Single());
var rpc = $"http://127.0.0.1:{port}";
var folder = Directory.CreateTempSubdirectory("stele-desktop-");
var ownerPath = Path.Combine(folder.FullName, "owner");
var developerPath = Path.Combine(folder.FullName, "developer");
var zipPath = Path.Combine(folder.FullName, "demo.zip");
try
{
    var chain = new ChainClient(rpc, 31337);
    Check(await chain.GetChainIdAsync() == 31337, "The desktop check requires a local Anvil chain.");

    using (var archive = ZipFile.Open(zipPath, ZipArchiveMode.Create))
    using (var entry = new StreamWriter(archive.CreateEntry("demo.txt").Open()))
        entry.Write("Desktop asset handoff.");

    var wallet = new Wallet.Binders.MainWindowBinder { RpcUrl = rpc, KeystorePath = ownerPath, KeystorePassword = "demo" };
    await wallet.CreateKeystoreCommand.ExecuteAsync(null);
    await wallet.SignDelegationCommand.ExecuteAsync(null);
    var developer = KeystoreOwnerSigner.Create(developerPath, "demo");
    using var http = new HttpClient();
    using var funded = await http.PostAsJsonAsync(rpc, new
    {
        jsonrpc = "2.0", id = 1, method = "anvil_setBalance",
        @params = new[] { developer.Address.Value, "0x8ac7230489e80000" }
    });
    funded.EnsureSuccessStatusCode();

    var minter = new Minter.Binders.MainWindowBinder
    {
        RpcUrl = rpc, KeystorePath = developerPath, KeystorePassword = "demo",
        ProductName = "Desktop Smoke", ProductSymbol = "DEMO", SelectedKind = ProductKind.Asset,
        ZipPath = zipPath, RecipientAddress = wallet.OwnerAddress, RecipientDelegateKey = wallet.DelegatePublicKey
    };
    await minter.ConnectCommand.ExecuteAsync(null);
    await minter.DeployCommand.ExecuteAsync(null);
    Check(minter.IsDeployed, minter.StatusMessage);
    await minter.MintCommand.ExecuteAsync(null);
    Check(minter.MintedTokens.Count == 1, minter.StatusMessage);
    var mint = minter.MintedTokens.Single();
    var certificatePath = Path.Combine(folder.FullName, "certificate.svg");
    await minter.ExportCertificateAsync(() => Task.FromResult<Stream?>(File.Create(certificatePath)));
    Check(File.Exists(certificatePath) && (await File.ReadAllTextAsync(certificatePath)).Contains(wallet.OwnerAddress),
        minter.StatusMessage);

    wallet.NewContractAddress = minter.ContractAddress;
    wallet.NewTokenId = mint.TokenId;
    await wallet.AddLicenseCommand.ExecuteAsync(null);
    Check(wallet.Licenses.Count == 1, wallet.StatusMessage);
    wallet.Licenses[0].IsSelected = true;
    await wallet.BindSelectedCommand.ExecuteAsync(null);
    await wallet.ImportWrappedKeyAsync(() => Task.FromResult<Stream?>(File.OpenRead(mint.WrappedKeyPath)));
    Check(wallet.Licenses[0].HasContentKey, wallet.StatusMessage);
    var proofPath = Path.Combine(folder.FullName, "proof.json");
    await wallet.ExportForCheckerAsync(() => Task.FromResult<Stream?>(File.Create(proofPath)));

    var checker = new Checker.Binders.MainWindowBinder
    {
        RpcUrl = rpc, DelegateKeystorePath = ownerPath + ".delegate", OutputFolder = folder.FullName
    };
    await checker.LoadFromWalletAsync(() => Task.FromResult<(Stream, string)?>((File.OpenRead(proofPath), "proof.json")));
    Check(checker.IsAssetProduct, checker.StatusMessage);
    checker.ContainerPath = minter.ContainerPath;
    checker.KeystorePassword = "demo";
    await checker.DecryptCommand.ExecuteAsync(null);
    Check(checker.ExtractedFiles.Count == 1 && checker.IsValid, checker.StatusMessage);
    var actualZip = await File.ReadAllBytesAsync(checker.ExtractedFiles[0]);
    var expectedZip = await File.ReadAllBytesAsync(zipPath);
    Check(actualZip.SequenceEqual(expectedZip), "Decrypted ZIP differed.");

    var tampered = await File.ReadAllBytesAsync(minter.ContainerPath);
    tampered[^1] ^= 1;
    checker.ContainerPath = Path.Combine(folder.FullName, "tampered.stele");
    await File.WriteAllBytesAsync(checker.ContainerPath, tampered);
    checker.KeystorePassword = "demo";
    await checker.DecryptCommand.ExecuteAsync(null);
    Check(checker.StatusMessage.Contains("authentication failed", StringComparison.OrdinalIgnoreCase)
        && checker.ExtractedFiles.Count == 1 && !File.Exists(Path.Combine(folder.FullName, "tampered.decrypted.zip")),
        checker.StatusMessage);
    Console.WriteLine("Minter, Wallet, and Checker asset handlers passed on Anvil, including SVG export and tamper rejection.");
}
finally
{
    foreach (var file in folder.EnumerateFiles())
        file.Delete();
    folder.Delete();
}

static void Check(bool condition, string message)
{
    if (!condition)
        throw new InvalidOperationException(message);
}
