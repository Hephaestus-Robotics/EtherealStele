using System.Collections.Generic;

namespace EtherealStele;

/// <summary>Everything needed to prove one token is bound to one device.</summary>
/// <param name="Leaf">This token's leaf.</param>
/// <param name="Proof">Merkle proof from the leaf to the batch root.</param>
/// <param name="Batch">The owner-signed batch.</param>
public record DeviceBinding(
    BindingLeaf Leaf,
    IReadOnlyList<byte[]> Proof,
    Signed<BindingBatch> Batch);
