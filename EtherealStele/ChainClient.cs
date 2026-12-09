#nullable enable

using System;
using System.Net.Http;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Nethereum.Web3;
using Nethereum.Web3.Accounts;

namespace EtherealStele;

// Provides connectivity to an Ethereum network and validates the configured chain.
public sealed class ChainClient : IChainClient
{
    // Tracks whether the configured RPC endpoint has passed chainID verification.
    private volatile bool _chainVerified;

    // Initializes the client with an RPC endpoint
    public ChainClient(
        string rpcUrl,
        BigInteger expectedChainId,
        EthAddress? sender = null)
        : this(rpcUrl, expectedChainId, sender, null)
    {
    }

    private ChainClient(string rpcUrl, BigInteger expectedChainId, EthAddress? sender, Account? account)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rpcUrl);

        if (expectedChainId.Sign < 0)
            throw new ArgumentOutOfRangeException(
                nameof(expectedChainId));

        if (sender.HasValue &&
            string.IsNullOrWhiteSpace(sender.Value.Value))
        {
            throw new ArgumentException(
                "Sender address is invalid.",
                nameof(sender));
        }

        Web3 = account is null ? new Web3(rpcUrl) : new Web3(account, rpcUrl);
        ExpectedChainId = expectedChainId;
        SenderAddress = sender?.Value;
    }

    /// <summary>Creates a client that signs transactions locally with an unlocked keystore.</summary>
    public static ChainClient FromKeystore(string rpcUrl, BigInteger expectedChainId, KeystoreOwnerSigner signer)
    {
        ArgumentNullException.ThrowIfNull(signer);
        if (expectedChainId.Sign <= 0 || expectedChainId.GetBitLength() > 256)
            throw new ArgumentOutOfRangeException(nameof(expectedChainId));

        return new ChainClient(rpcUrl, expectedChainId, signer.Address, signer.CreateTransactionAccount(expectedChainId));
    }

    // Returns the chainID this client is configured to use.
    public BigInteger ExpectedChainId { get; }

    // Provides access to the underlying Nethereum Web3 client.
    internal IWeb3 Web3 { get; }

    // Stores the optional Ethereum address used as the transaction sender.
    internal string? SenderAddress { get; }

    // Retrieves the chainID reported by the RPC endpoint.
    public async Task<BigInteger> GetChainIdAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            var result = await Web3.Eth.ChainId
                .SendRequestAsync()
                .WaitAsync(cancellationToken);

            return result.Value;
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new ChainUnavailableException(
                "Couldn't read the chain ID.", ex);
        }
    }

    // Verfies that the connected RPC endpoint reports to the expected chainID.
    internal async Task EnsureExpectedChainAsync(
        CancellationToken cancellationToken = default)
    {
        if (_chainVerified)
            return;

        var actual = await GetChainIdAsync(cancellationToken);

        if (actual != ExpectedChainId)
        {
            throw new WrongChainException(
                $"Expected chain {ExpectedChainId} " +
                $"but the endpoint reports chain {actual}.");
        }

        _chainVerified = true;
    }

    // Validates that a requested chainID matches the client's configured chain.
    internal void EnsureMatches(BigInteger requestedChainId)
    {
        if (requestedChainId != ExpectedChainId)
        {
            throw new WrongChainException(
                $"The license is on chain {requestedChainId} " +
                $"but this client is configured for chain " +
                $"{ExpectedChainId}.");
        }
    }

    // Returns the configured sender address 
    // Throws InvalidOperationException if none is given.
    internal string RequireSender()
    {
        return SenderAddress ??
            throw new InvalidOperationException(
                "This chain client has no sender account. " +
                "Pass one to the constructor to send transactions."
            );
    }

    // Determines whether an exception represents a smart contract execution revert or not.
    internal static bool IsRevert(Exception ex)
    {
        return ex.GetType().Name is
            "SmartContractRevertException" or
            "SmartContractCustomErrorRevertException";
    }

    // Determines whether an exception represents an RPC or network transport failure.
    internal static bool IsTransport(Exception ex)
    {
        return ex is HttpRequestException ||
            ex.GetType().Name is
                "RpcClientUnknownException" or
                "RpcClientTimeoutException";
    }
}
