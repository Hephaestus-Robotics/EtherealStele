using System.Numerics;
using Nethereum.ABI.FunctionEncoding.Attributes;

namespace EtherealStele;

/// <summary>
/// Key D's short-lived statement that a binding is current.  Enables offline grace.
/// </summary>
[Struct("BindingAttestation")]
public class BindingAttestation
{
    [Parameter("address", "contract", 1)]
    public string Contract { get; set; } = "";
    
    [Parameter("uint256", "tokenId", 2)]
    public BigInteger TokenId { get; set; }
    
    [Parameter("address", "owner", 3)]
    public string Owner { get; set; } = "";
    
    [Parameter("address", "device", 4)]
    public string Device { get; set; } = "";
    
    [Parameter("uint64", "sequence", 5)]
    public ulong Sequence { get; set; }
    
    [Parameter("uint64", "issuedAt", 6)]
    public ulong IssuedAt { get; set; }
    
    [Parameter("uint64", "expiresAt", 7)]
    public ulong ExpiresAt { get; set; }
}
