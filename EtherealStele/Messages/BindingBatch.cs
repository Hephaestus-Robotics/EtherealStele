using Nethereum.ABI.FunctionEncoding.Attributes;

namespace EtherealStele;

/// <summary>
/// The Merkle root over a batch of leaves. Signed once by the owner key.
/// </summary>
[Struct("BindingBatch")]
public class BindingBatch
{
    [Parameter("bytes32", "root", 1)]
    public byte[] Root { get; set; } = [];
    
    [Parameter("uint32", "leafCount", 2)]
    public uint LeafCount { get; set; }
    
    /// <summary>Every leaf in the batch must name this device.</summary>
    [Parameter("address", "device", 3)]
    public string Device { get; set; } = "";
    
    [Parameter("uint64", "issuedAt", 4)]
    public ulong IssuedAt { get; set; }
}
