namespace EtherealStele
{
    /// <summary>An EIP-712 message and its signature, used for delegations, batches, and attestations.</summary>
    public sealed record Signed<T>(T Message, string Signature) where T : class;
}
