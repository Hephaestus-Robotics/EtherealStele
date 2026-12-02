using Nethereum.ABI.FunctionEncoding.Attributes;

namespace EtherealStele;

/// <summary>
/// The owner authorizes key D to act for them.  Signed by the owner key.
/// </summary>
[Struct("Delegation")]
public class Delegation
{
    [Parameter("address", "owner", 1)]
    public string Owner { get; set; } = "";
    
    [Parameter("address", "delegate", 2)]
    public string Delegate { get; set; } = "";
    
    /// <summary>Key D's uncompressed public key.  Content keys are wrapped to it.</summary>
    [Parameter("bytes", "delegatePublicKey", 3)]
    public byte[] DelegatePublicKey { get; set; } = [];
    
    [Parameter("uint64", "issuedAt", 4)]
    public ulong IssuedAt { get; set; }
    
    [Parameter("uint64", "expiresAt", 5)]
    public ulong ExpiresAt { get; set; }
}
