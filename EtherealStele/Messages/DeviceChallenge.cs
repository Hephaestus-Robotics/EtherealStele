using System.Numerics;
using Nethereum.ABI.FunctionEncoding.Attributes;

namespace EtherealStele;

[Struct("DeviceChallenge")]
public class DeviceChallenge
{
    /// <summary>Random 32 bytes, never reused.</summary>
    [Parameter("bytes32", "nonce", 1)]
    public byte[] Nonce { get; set; } = [];
    
    [Parameter("address", "contract", 2)]
    public string Contract { get; set; } = "";
    
    [Parameter("uint256", "tokenId", 3)]
    public BigInteger TokenId { get; set; }
    
    [Parameter("uint64", "issuedAt", 4)]
    public ulong IssuedAt { get; set; }
    
    [Parameter("uint64", "expiresAt", 5)]
    public ulong ExpiresAt { get; set; }
}
