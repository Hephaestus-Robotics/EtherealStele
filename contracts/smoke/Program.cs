using EtherealStele.Generated.EtherealSteleLicense;
using EtherealStele.Generated.EtherealSteleLicense.ContractDefinition;
using Nethereum.Web3;

// Runs the Merkle Tree checks when the --merkle-only argument is given.
// Doesn't execute any other test if this is given.
if (args.Length == 1 && args[0] == "--merkle-only")
{
    Day3MerkleVectorChecks.Run();

    Console.WriteLine(
        "Day 3 Merkle checks passed.");

    return;
}

Day3MerkleVectorChecks.Run();


var port = args.Length == 0 ? 8545 : int.Parse(args.Single());
var web3 = new Web3($"http://127.0.0.1:{port}");
var chainId = await web3.Eth.ChainId.SendRequestAsync();
if (chainId.Value != 31337)
    throw new InvalidOperationException("The smoke test requires a local Anvil chain with chain ID 31337.");

var accounts = await web3.Eth.Accounts.SendRequestAsync();
if (accounts.Length < 2)
    throw new InvalidOperationException("Anvil must provide at least two unlocked development accounts.");

var admin = accounts[0];
var buyer = accounts[1];
const string metadataBaseUri = "https://example.invalid/licenses/";
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
var deployment = await EtherealSteleLicenseService.DeployContractAndWaitForReceiptAsync(
    web3, new EtherealSteleLicenseDeployment
    {
        FromAddress = admin,
        Admin = admin,
        Name = "EtherealStele Smoke Test",
        Symbol = "STELE",
        MetadataBaseURI = metadataBaseUri
    }, timeout);
if (deployment.Status?.Value != 1 || string.IsNullOrEmpty(deployment.ContractAddress))
    throw new InvalidOperationException("Deployment failed.");

var contract = new EtherealSteleLicenseService(web3, deployment.ContractAddress);
var registration = await contract.RegisterProductRequestAndWaitForReceiptAsync(new RegisterProductFunction
{
    FromAddress = admin,
    ProductId = 1,
    Kind = 0,
    ContentKeyHash = new byte[32]
}, timeout);
var mint = await contract.MintRequestAndWaitForReceiptAsync(new MintFunction
{
    FromAddress = admin,
    ProductId = 1,
    Recipient = buyer
}, timeout);
if (registration.Status?.Value != 1 || mint.Status?.Value != 1)
    throw new InvalidOperationException("Product registration or mint failed.");

var product = await contract.GetProductQueryAsync(1);
var license = await contract.GetLicenseQueryAsync(1);
var owner = await contract.OwnerOfQueryAsync(1);
if (product.Kind != 0 || !product.ContentKeyHash.SequenceEqual(new byte[32]) ||
    license.ProductId != 1 || license.Uri != metadataBaseUri + "1" ||
    !string.Equals(license.Owner, buyer, StringComparison.OrdinalIgnoreCase) ||
    !string.Equals(owner, buyer, StringComparison.OrdinalIgnoreCase))
{
    throw new InvalidOperationException("The contract returned unexpected product or license data.");
}

Console.WriteLine($"C# smoke test passed for {deployment.ContractAddress}, token 1, owner {owner}.");
