using System.Collections.Generic;
using System.Numerics;
using Nethereum.Signer;

namespace EtherealStele;

public static class DeviceBindings
{
    /// <summary>
    /// Builds the tree, has the owner sign the root once, and returns one binding per leaf.
    /// All leaves must name the same device.
    /// </summary>
    public static IReadOnlyList<DeviceBinding> Bind(
        IReadOnlyList<BindingLeaf> leaves, BigInteger chainId, EthECKey owner)
    {
        //
    }

    /// <summary>
    /// Checks the proof against the root, that the batch signature recovers to
    /// <paramref name="expectedOwner"/>, and that the leaf's device matches the batch.
    /// Does not touch the chain.
    /// </summary>
    public static VerificationFailure Verify(DeviceBinding binding, BigInteger chainId, string expectedOwner)
    {
        //
    }
}
