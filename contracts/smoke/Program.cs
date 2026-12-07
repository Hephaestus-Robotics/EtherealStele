using EtherealStele.Generated.EtherealSteleLicense;
using EtherealStele.Generated.EtherealSteleLicense.ContractDefinition;
using Nethereum.Web3;
using System.IO.Compression;
using EtherealStele;
using System.Numerics;
using System.Net.Http;
using System.Text;
using System.Text.Json;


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

var contractAddress = new EthAddress(deployment.ContractAddress);
var chain = new ChainClient(
    $"http://127.0.0.1:{port}",
    new BigInteger(31337),
    new EthAddress(admin)
);

var licenseContract = new LicenseContract(chain);

// Create the owner and delegate keystores.
string walletDirectory = Path.Combine(
    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
    "EtherealStele",
    "Day5Demo"
);

Directory.CreateDirectory(walletDirectory);

string ownerPath = Path.Combine(walletDirectory, "owner.keystore.json");
string delegatePath = Path.Combine(walletDirectory, "delegate.keystore.json");

const string demoPassword = "day5-local-demo-only";

IOwnerSigner ownerSigner = File.Exists(ownerPath)
    ? new KeystoreOwnerSigner(ownerPath, demoPassword)
    : KeystoreOwnerSigner.Create(ownerPath, demoPassword);

var delegateKeys = new DelegateKeyStore(delegatePath, demoPassword);
ISteleSigner keyD = delegateKeys.GetOrCreateSigner();

// Register a separate asset product.
// Product 1 above remains the original license-only product.
byte[] contentKey = ContentKeys.Generate();

var assetProductId = new ProductId(2);
var contentKeyHash = new Hash32("0x" + Convert.ToHexStringLower(ContentKeys.Hash(contentKey)));

await licenseContract.RegisterProductAsync(
    contractAddress,
    new ProductInfo(
        assetProductId,
        ProductKind.Asset,
        contentKeyHash
    )
);

MintResult assetMint = await licenseContract.MintAsync(
    contractAddress,
    new MintRequest(assetProductId, ownerSigner.Address));

LicenseRef assetLicense = assetMint.License;

// Create an owner-signed delegation authorizing key D.
var delegationService = new DelegationService();

DateTimeOffset issuedAt = DateTimeOffset.UtcNow;

Delegation delegation = delegationService.Create(
    ownerSigner.Address,
    keyD.Address,
    delegateKeys.GetPublicKey(),
    issuedAt,
    issuedAt.AddHours(24)
);

Signed<Delegation> signedDelegation = delegationService.Sign(
    delegation,
    chain.ExpectedChainId,
    ownerSigner
);

// Bind the asset license to the delegate device.
var bindingLeaf = new BindingLeaf
{
    ChainId = chain.ExpectedChainId,
    Contract = contractAddress.Value,
    TokenId = assetLicense.TokenId,
    Device = keyD.Address.Value,
    Sequence = 1
};

var bindingService = new DeviceBindingService();

DeviceBinding binding = bindingService.Bind(new[] { bindingLeaf }, chain.ExpectedChainId, ownerSigner)[0];

// Issue the delegate-signed attestation.
var attestationIssuer = new AttestationIssuer();

Signed<BindingAttestation> attestation = attestationIssuer.Issue(
    binding,
    ownerSigner.Address.Value,
    keyD
);

// Verify the license against the live contract.
var verifier = new LicenseVerifier(chain, licenseContract);

DeviceChallenge challenge = verifier.CreateChallenge(assetLicense);

Signed<DeviceChallenge> challengeResponse = keyD.Sign(
    challenge,
    chain.ExpectedChainId
);

VerificationResult verification = await verifier.VerifyAsync(
    assetLicense,
    signedDelegation,
    binding,
    attestation,
    challengeResponse
);

if (!verification.IsValid || !verification.CheckedOnChain)
{
    throw new InvalidOperationException(
        $"License verification failed: {verification.Failure}"
    );
}

Console.WriteLine(
    $"License verification passed for token {assetLicense.TokenId}."
);

// Package a ZIP payload and encrypt it with the content key.
byte[] zipPayload;

using (var zipStream = new MemoryStream())
{
    using (var archive = new ZipArchive(
        zipStream,
        ZipArchiveMode.Create,
        true))
    {
        var entry = archive.CreateEntry("demo.txt");

        using var writer = new StreamWriter(entry.Open());
        writer.Write("EtherealStele Day 5 asset demonstration.");
    }

    zipPayload = zipStream.ToArray();
}

var assetPackager = new AssetPackager();

AssetContainer container = assetPackager.Package(
    chain.ExpectedChainId,
    contractAddress,
    assetProductId,
    zipPayload,
    contentKey
);

// Wrap the content key for the delegate.
var storefrontWrapper = new EciesKeyWrapper();

WrappedContentKey wrappedKey = storefrontWrapper.Wrap(
    contentKey,
    delegateKeys.GetPublicKey()
);

// Unwrap the content key using the delegate keystore.
var walletWrapper = new EciesKeyWrapper(delegateKeys);

byte[] unwrappedKey = walletWrapper.Unwrap(wrappedKey);

// Decrypt the asset and verify the original ZIP payload.
var assetDecryptor = new AssetDecryptor();

byte[] decryptedPayload = assetDecryptor.Decrypt(
    container,
    unwrappedKey);

if (!decryptedPayload.SequenceEqual(zipPayload))
{
    throw new InvalidOperationException("The decrypted asset does not match the original ZIP payload.");
}

Console.WriteLine("Asset packaging and decryption test passed.");

// Confirm that the original owner currently owns the token.
var originalOwner = ownerSigner.Address.Value;
var newOwner = buyer;

var currentOwner = await contract.OwnerOfQueryAsync(assetLicense.TokenId);

if (!string.Equals(
    currentOwner,
    originalOwner,
    StringComparison.OrdinalIgnoreCase)
    )
{
    throw new InvalidOperationException("The original owner does not own the asset license before resale.");
}

using var resaleHttpClient = new HttpClient();

var rpcUrl = $"http://127.0.0.1:{port}";

// Impersonate the original owner using Anvil.
var impersonateRequest = new
{
    jsonrpc = "2.0",
    id = 1,
    method = "anvil_impersonateAccount",
    @params = new object[] { originalOwner }
};

using var impersonateContent = new StringContent(
    JsonSerializer.Serialize(impersonateRequest),
    Encoding.UTF8,
    "application/json"
);

using var impersonateResponse = await resaleHttpClient.PostAsync(rpcUrl, impersonateContent);

impersonateResponse.EnsureSuccessStatusCode();

using var impersonateDocument = JsonDocument.Parse(await impersonateResponse.Content.ReadAsStringAsync());

if (impersonateDocument.RootElement.TryGetProperty("error", out var impersonateError))
{
    throw new InvalidOperationException(
        $"Anvil impersonation failed: {impersonateError}");
}

// Give the impersonated owner ETH to pay for gas.
var balanceRequest = new
{
    jsonrpc = "2.0",
    id = 2,
    method = "anvil_setBalance",
    @params = new object[]
    {
        originalOwner,
        "0x3635c9adc5dea00000"
    }
};

using var balanceContent = new StringContent(
    JsonSerializer.Serialize(balanceRequest),
    Encoding.UTF8,
    "application/json"
);

using var balanceResponse = await resaleHttpClient.PostAsync(rpcUrl, balanceContent);

balanceResponse.EnsureSuccessStatusCode();

using var balanceDocument = JsonDocument.Parse(await balanceResponse.Content.ReadAsStringAsync());

if (balanceDocument.RootElement.TryGetProperty("error", out var balanceError))
{
    throw new InvalidOperationException($"Anvil balance update failed: {balanceError}");
}

// Encode transferFrom(originalOwner, newOwner, tokenId).
string transferData =
    "0x23b872dd" +
    originalOwner.Replace("0x", "").ToLowerInvariant().PadLeft(64, '0') +
    newOwner.Replace("0x", "").ToLowerInvariant().PadLeft(64, '0') +
    Convert.ToHexString(
        assetLicense.TokenId.ToByteArray(
            isUnsigned: true,
            isBigEndian: true))
        .ToLowerInvariant()
        .PadLeft(64, '0');

// Submit the NFT transfer transaction.
var transferRequest = new
{
    jsonrpc = "2.0",
    id = 3,
    method = "eth_sendTransaction",
    @params = new object[]
    {
        new
        {
            from = originalOwner,
            to = contractAddress.Value,
            data = transferData,
            gas = "0x493e0"
        }
    }
};

using var transferContent = new StringContent(
    JsonSerializer.Serialize(transferRequest),
    Encoding.UTF8,
    "application/json"
);

using var transferResponse = await resaleHttpClient.PostAsync(rpcUrl, transferContent);

transferResponse.EnsureSuccessStatusCode();

using var transferDocument = JsonDocument.Parse(await transferResponse.Content.ReadAsStringAsync());

if (transferDocument.RootElement.TryGetProperty("error", out var transferError))
{
    throw new InvalidOperationException($"Anvil transfer failed: {transferError}");
}

string transferHash = transferDocument.RootElement
    .GetProperty("result")
    .GetString()
    ?? throw new InvalidOperationException("Anvil did not return a transaction hash.");

// Wait for the transfer transaction to be mined.
JsonElement transferReceipt = default;
bool receiptFound = false;

for (int attempt = 0; attempt < 30; attempt++)
{
    var receiptRequest = new
    {
        jsonrpc = "2.0",
        id = 4,
        method = "eth_getTransactionReceipt",
        @params = new object[] { transferHash }
    };

    using var receiptContent = new StringContent(
        JsonSerializer.Serialize(receiptRequest),
        Encoding.UTF8,
        "application/json"
    );

    using var receiptResponse = await resaleHttpClient.PostAsync(
        rpcUrl,
        receiptContent
    );

    receiptResponse.EnsureSuccessStatusCode();

    using var receiptDocument = JsonDocument.Parse(await receiptResponse.Content.ReadAsStringAsync());

    if (receiptDocument.RootElement.TryGetProperty(
        "error",
        out var receiptError)
       )
    {
        throw new InvalidOperationException($"Anvil receipt request failed: {receiptError}");
    }

    var result = receiptDocument.RootElement.GetProperty("result");

    if (result.ValueKind != JsonValueKind.Null)
    {
        transferReceipt = result.Clone();
        receiptFound = true;
        break;
    }

    await Task.Delay(1000);
}

if (!receiptFound)
{
    throw new TimeoutException("The resale transaction was not mined.");
}

// Stop impersonating the original owner.
var stopImpersonationRequest = new
{
    jsonrpc = "2.0",
    id = 5,
    method = "anvil_stopImpersonatingAccount",
    @params = new object[] { originalOwner }
};

using var stopImpersonationContent = new StringContent(
    JsonSerializer.Serialize(stopImpersonationRequest),
    Encoding.UTF8,
    "application/json"
);

using var stopImpersonationResponse = await resaleHttpClient.PostAsync(rpcUrl, stopImpersonationContent);

stopImpersonationResponse.EnsureSuccessStatusCode();

using var stopImpersonationDocument = JsonDocument.Parse(await stopImpersonationResponse.Content.ReadAsStringAsync());

if (stopImpersonationDocument.RootElement.TryGetProperty(
    "error",
    out var stopImpersonationError)
    )
{
    throw new InvalidOperationException($"Anvil could not stop impersonating the owner: {stopImpersonationError}");
}

if (transferReceipt.GetProperty("status").GetString() != "0x1")
{
    throw new InvalidOperationException("The resale transaction failed.");
}

// Confirm that the new owner received the token.
var transferredOwner = await contract.OwnerOfQueryAsync(assetLicense.TokenId);

if (!string.Equals(transferredOwner, newOwner, StringComparison.OrdinalIgnoreCase))
{
    throw new InvalidOperationException("The NFT transfer did not update ownership.");
}

Console.WriteLine($"Resale: token transferred from {originalOwner} to {newOwner}. Test passed");

// Create a fresh challenge because the previous challenge was already used.
DeviceChallenge resaleChallenge = verifier.CreateChallenge(assetLicense);

Signed<DeviceChallenge> resaleChallengeResponse = keyD.Sign(resaleChallenge, chain.ExpectedChainId);

// Verify using the original owner's delegation and attestation.
VerificationResult resaleVerification = await verifier.VerifyAsync(
    assetLicense,
    signedDelegation,
    binding,
    attestation,
    resaleChallengeResponse
);

// Verification must fail because the original owner no longer owns the token.
if (resaleVerification.Failure != VerificationFailure.NotOwner ||
    !resaleVerification.CheckedOnChain)
{
    throw new InvalidOperationException(
        $"Expected NotOwner after resale, but received " +
        $"{resaleVerification.Failure}. On-chain check: " +
        $"{resaleVerification.CheckedOnChain}."
    );
}

Console.WriteLine("Resale verification failed as expected: NotOwner. Test passed");