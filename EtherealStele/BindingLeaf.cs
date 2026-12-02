using System.Numerics;
using Nethereum.ABI.FunctionEncoding.Attributes;

namespace EtherealStele;

/// <summary>
/// One leaf of a binding batch. Not signed directly.
/// </summary>
public class BindingLeaf
{
    [Parameter("uint256", "chainId", 1)]
    public BigInteger ChainId { get; set; }
    
    [Parameter("address", "contract", 2)]
    public string Contract { get; set; } = "";
    
    [Parameter("uint256", "tokenId", 3)]
    public BigInteger TokenId { get; set; }
    
    [Parameter("address", "device", 4)]
    public string Device { get; set; } = "";
    
    /// <summary>Increases each time this token is rebound.</summary>
    [Parameter("uint64", "sequence", 5)]
    public ulong Sequence { get; set; }
}
