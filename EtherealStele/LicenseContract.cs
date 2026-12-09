#nullable enable

using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EtherealStele.Generated.EtherealSteleLicense;
using EtherealStele.Generated.EtherealSteleLicense.ContractDefinition;
using Nethereum.Contracts;
using Nethereum.RPC.Eth.DTOs;

namespace EtherealStele;

// Reads and writes a developer's license contract
public sealed class LicenseContract : ILicenseContract
{
    // How long to wait for a transaction to be mined before stopping
    private static readonly TimeSpan ReceiptTimeout = TimeSpan.FromSeconds(60);

    private readonly ChainClient _chain;

    // Creates a contract wrapper that talks to the chain throuugh the 
    // chain connection. 
    public LicenseContract(ChainClient chain)
    {
        _chain = chain ?? throw new ArgumentNullException(nameof(chain));
    }

    // Registers a product and waits for confirmation. 
    /// <summary>Deploys a license contract with the transaction sender as its administrator.</summary>
    public async Task<EthAddress> DeployAsync(string name, string symbol, string metadataBaseUri = "",
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        ArgumentException.ThrowIfNullOrWhiteSpace(symbol);
        ArgumentNullException.ThrowIfNull(metadataBaseUri);
        await _chain.EnsureExpectedChainAsync(cancellationToken);
        var sender = _chain.RequireSender();
        var deployment = new EtherealSteleLicenseDeployment
        {
            FromAddress = sender,
            Admin = sender,
            Name = name,
            Symbol = symbol,
            MetadataBaseURI = metadataBaseUri
        };
        var receipt = await SendAsync(cts => EtherealSteleLicenseService.DeployContractAndWaitForReceiptAsync(
            _chain.Web3, deployment, cts), cancellationToken);
        return new EthAddress(receipt.ContractAddress);
    }

    public async Task<Hash32> RegisterProductAsync(EthAddress contract, ProductInfo product,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(product);

        if (!Enum.IsDefined(product.Kind))
        {
            throw new ArgumentOutOfRangeException(nameof(product), "Unknown product kind");
        }

        if (product.Kind == ProductKind.Asset && product.ContentKeyHash is null)
        {
            throw new ArgumentException(nameof(product), "Asset products require a content key hash");
        }

        if (product.Kind == ProductKind.License && product.ContentKeyHash is not null)
        {
            throw new ArgumentException(nameof(product), "License products must not have a content key hash");
        }

        await _chain.EnsureExpectedChainAsync(cancellationToken);

        var service = ServiceFor(contract);
        var message = new RegisterProductFunction
        {
            FromAddress = _chain.RequireSender(),
            ProductId = product.Id.Value,
            Kind = (byte)product.Kind,
            ContentKeyHash = product.ContentKeyHash is { } hash ? ToBytes(hash) : new byte[32]
        };

        var receipt = await SendAsync(cts => service.RegisterProductRequestAndWaitForReceiptAsync(message, cts),
            cancellationToken);
        return new Hash32(receipt.TransactionHash);
    }

    // Reads a product's kind and content key
    public async Task<ProductInfo> GetProductAsync(EthAddress contract, ProductId productId,
        CancellationToken cancellationToken = default)
    {
        await _chain.EnsureExpectedChainAsync(cancellationToken);

        var service = ServiceFor(contract);
        var dto = await GuardAsync(() => service.GetProductQueryAsync(productId.Value), cancellationToken);
        if (!Enum.IsDefined((ProductKind)dto.Kind))
            throw new SteleException($"The contract returned an unknown product kind ({dto.Kind}).");

        Hash32? commitment = null;
        if (dto.ContentKeyHash is { Length: > 0 } bytes && bytes.Any(b => b != 0))
            commitment = new Hash32("0x" + Convert.ToHexString(bytes));

        return new ProductInfo(productId, (ProductKind)dto.Kind, commitment);
    }

    // Reads a token's product, owner, and metadata URI
    public async Task<LicenseInfo> GetLicenseAsync(LicenseRef license, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(license);
        _chain.EnsureMatches(license.ChainId);
        await _chain.EnsureExpectedChainAsync(cancellationToken);

        var service = ServiceFor(new EthAddress(license.Contract));
        var dto = await GuardAsync(() => service.GetLicenseQueryAsync(license.TokenId), cancellationToken);
        return new LicenseInfo(license, new ProductId(dto.ProductId), new EthAddress(dto.Owner), dto.Uri);
    }

    // Reads the current chain owner of a token. It is only valid while its owner matches 
    public async Task<EthAddress> GetOwnerAsync(LicenseRef license, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(license);
        _chain.EnsureMatches(license.ChainId);
        await _chain.EnsureExpectedChainAsync(cancellationToken);

        var service = ServiceFor(new EthAddress(license.Contract));
        var owner = await GuardAsync(() => service.OwnerOfQueryAsync(license.TokenId), cancellationToken);
        return new EthAddress(owner);
    }

    // Mints one license, waits for confirmation and returns the new token and transaction hash.
    public async Task<MintResult> MintAsync(EthAddress contract, MintRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        await _chain.EnsureExpectedChainAsync(cancellationToken);

        var service = ServiceFor(contract);
        var message = new MintFunction
        {
            FromAddress = _chain.RequireSender(),
            ProductId = request.ProductId.Value,
            Recipient = request.Recipient.Value
        };

        var receipt = await SendAsync(cts => service.MintRequestAndWaitForReceiptAsync(message, cts),
            cancellationToken);

        var minted = receipt.DecodeAllEvents<LicenseMintedEventDTO>()
            .FirstOrDefault(e => string.Equals(e.Log.Address, contract.Value, StringComparison.OrdinalIgnoreCase));
        if (minted is null)
            throw new TransactionRevertedException("The mint transaction did not emit a LicenseMinted event.");

        return new MintResult(
            new LicenseRef(_chain.ExpectedChainId, contract.Value, minted.Event.TokenId),
            new Hash32(receipt.TransactionHash));
    }

    private EtherealSteleLicenseService ServiceFor(EthAddress contract)
    {
        if (contract.Value is null)
            throw new ArgumentException("A contract address is required.", nameof(contract));

        return new EtherealSteleLicenseService(_chain.Web3, contract.Value);
    }

    private static async Task<TransactionReceipt> SendAsync(
        Func<CancellationTokenSource, Task<TransactionReceipt>> send, CancellationToken cancellationToken)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        cts.CancelAfter(ReceiptTimeout);

        var receipt = await GuardAsync(() => send(cts), cancellationToken);
        if (receipt.Status?.Value != 1)
            throw new TransactionRevertedException("The transaction was mined but reverted.");

        return receipt;
    }

    private static async Task<T> GuardAsync<T>(Func<Task<T>> action, CancellationToken cancellationToken)
    {
        try
        {
            return await action();
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            throw new ChainUnavailableException("Timed out waiting for the chain to respond.");
        }
        catch (Exception ex) when (ChainClient.IsRevert(ex))
        {
            throw new TransactionRevertedException($"The contract rejected the request: {ex.Message}", ex);
        }
        catch (Exception ex) when (ChainClient.IsTransport(ex))
        {
            throw new ChainUnavailableException("The chain endpoint could not be reached.", ex);
        }
    }

    private static byte[] ToBytes(Hash32 hash) => Convert.FromHexString(hash.Value.AsSpan(2));
}
