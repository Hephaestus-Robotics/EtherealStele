#nullable enable

using System.Numerics;

namespace EtherealStele;

// Provides the configuration settings required to initialize a SteleClient.
public sealed class SteleOptions
{
    // Gets or sets the Ethereum JSON-RPC endpoint.
    public string RpcUrl { get; set; } = "http://127.0.0.1:8545";

    // Gets or sets the expected Ethereum chain ID.
    public BigInteger ChainId { get; set; } = 31337;

    // Gets or sets the optional address used to submit transactions.
    public EthAddress? Sender { get; set; }
}
