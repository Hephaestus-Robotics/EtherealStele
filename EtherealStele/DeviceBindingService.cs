
#nullable enable

using System;
using System.Collections.Generic;
using System.Numerics;

namespace EtherealStele;

// Creates and verifies owner-signed device binding batches.
public sealed class DeviceBindingService : IDeviceBindingService
{
    private readonly IMerkleTree _merkleTree;
    private readonly TimeProvider _timeProvider;

    // Initializes the device binding service with the Merkle Tree.
    public DeviceBindingService(
        IMerkleTree? merkleTree = null,
        TimeProvider? timeProvider = null)
    {
        _merkleTree = merkleTree ?? new StandardMerkleTree();
        _timeProvider = timeProvider ?? TimeProvider.System;
    }


    public IReadOnlyList<DeviceBinding> Bind(
        IReadOnlyList<BindingLeaf> leaves,
        BigInteger chainId,
        IOwnerSigner owner)
    {
        ArgumentNullException.ThrowIfNull(leaves);
        ArgumentNullException.ThrowIfNull(owner);

        ValidateChainId(chainId);

        if (leaves.Count == 0)
        {
            throw new ArgumentException(
                "At least one license must be bound.",
                nameof(leaves));
        }

        var snapshot = new BindingLeaf[leaves.Count];

        string? batchDevice = null;

        for (int i = 0; i < leaves.Count; i++)
        {
            BindingLeaf source = leaves[i] ??
                throw new ArgumentException(
                    $"Leaf {i} is null.",
                    nameof(leaves));

            if (source.ChainId != chainId)
            {
                throw new ArgumentException(
                    $"Leaf {i} belongs to a different chain.",
                    nameof(leaves));
            }

            if (source.TokenId.Sign < 0 ||
                source.TokenId >= (BigInteger.One << 256))
            {
                throw new ArgumentOutOfRangeException(
                    nameof(leaves),
                    $"Leaf {i} has an invalid token ID.");
            }

            string contract =
                new EthAddress(source.Contract).Value;

            string device =
                new EthAddress(source.Device).Value;

            if (batchDevice is null)
            {
                batchDevice = device;
            }
            else if (!string.Equals(
                batchDevice,
                device,
                StringComparison.Ordinal))
            {
                throw new ArgumentException(
                    "Every leaf in a binding batch must name the same device.",
                    nameof(leaves));
            }

            snapshot[i] = new BindingLeaf
            {
                ChainId = source.ChainId,
                Contract = contract,
                TokenId = source.TokenId,
                Device = device,
                Sequence = source.Sequence
            };
        }

        long issuedAt =
            _timeProvider.GetUtcNow().ToUnixTimeSeconds();

        if (issuedAt < 0)
        {
            throw new InvalidOperationException(
                "The system clock is before the Unix epoch.");
        }

        // Generates the Merkle Tree root.
        Hash32 root = _merkleTree.GetRoot(snapshot);

        // Creates the batch that the owner will sign.
        var batch = new BindingBatch
        {
            Root = Convert.FromHexString(root.Value[2..]),
            LeafCount = checked((uint)snapshot.Length),
            Device = batchDevice!,
            IssuedAt = (ulong)issuedAt
        };

        // One owner signature for the entire batch.
        Signed<BindingBatch> signedBatch =
            owner.Sign(batch, chainId) ??
            throw new SignatureInvalidException(
                "The owner signer did not return a signed binding batch.");

        if (signedBatch.Message is null ||
            SteleSigning.RecoverSigner(
                signedBatch,
                chainId) != owner.Address)
        {
            throw new SignatureInvalidException(
                "The binding batch was not signed by the supplied owner key.");
        }

        var bindings =
            new DeviceBinding[snapshot.Length];

        // Generates an individual proof for every leaf.
        for (int i = 0; i < snapshot.Length; i++)
        {
            IReadOnlyList<Hash32> hashes =
                _merkleTree.GetProof(snapshot, i);

            var proof = new byte[hashes.Count][];

            for (int j = 0; j < hashes.Count; j++)
            {
                proof[j] = Convert.FromHexString(
                    new Hash32(hashes[j].Value).Value[2..]);
            }

            bindings[i] = new DeviceBinding(
                snapshot[i],
                proof,
                signedBatch);
        }

        return Array.AsReadOnly(bindings);
    }


    public VerificationFailure Verify(
        DeviceBinding binding,
        BigInteger chainId,
        string expectedOwner)
    {
        if (binding is null ||
            binding.Leaf is null ||
            binding.Batch is null ||
            binding.Batch.Message is null ||
            binding.Proof is null)
        {
            return VerificationFailure.BindingProofInvalid;
        }

        if (!IsValidChainId(chainId) ||
            binding.Leaf.ChainId != chainId)
        {
            return VerificationFailure.WrongChain;
        }

        try
        {
            BindingLeaf leaf = binding.Leaf;
            BindingBatch batch = binding.Batch.Message;

            if (batch.LeafCount == 0 ||
                batch.Root is not { Length: 32 })
            {
                return VerificationFailure.BindingProofInvalid;
            }

            // The leaf must name the same device as the batch.
            if (new EthAddress(leaf.Device) !=
                new EthAddress(batch.Device))
            {
                return VerificationFailure.DeviceMismatch;
            }

            // Convert the proof from byte[] to Hash32.
            // This is so the Merkle Tree implementation can use hashes
            // when verifying the leaf's inclusion in the branch.
            var proof = new Hash32[binding.Proof.Count];

            for (int i = 0; i < binding.Proof.Count; i++)
            {
                byte[] item = binding.Proof[i];

                if (item is not { Length: 32 })
                    return VerificationFailure.BindingProofInvalid;

                proof[i] = new Hash32(
                    "0x" + Convert.ToHexStringLower(item));
            }

            var root = new Hash32(
                "0x" + Convert.ToHexStringLower(batch.Root));

            // Verify the Merkle proof.
            if (!_merkleTree.Verify(leaf, proof, root))
            {
                return VerificationFailure.BindingProofInvalid;
            }

            // Verify the owner's batch signature.
            var owner = new EthAddress(expectedOwner);

            if (SteleSigning.RecoverSigner(
                binding.Batch,
                chainId) != owner)
            {
                return VerificationFailure.BindingProofInvalid;
            }

            return VerificationFailure.None;
        }
        catch (Exception ex) when (
            ex is ArgumentException ||
            ex is FormatException ||
            ex is OverflowException ||
            ex is SignatureInvalidException)
        {
            return VerificationFailure.BindingProofInvalid;
        }
    }

    private static void ValidateChainId(BigInteger chainId)
    {
        if (!IsValidChainId(chainId))
            throw new ArgumentOutOfRangeException(nameof(chainId));
    }

    private static bool IsValidChainId(BigInteger chainId)
    {
        return chainId > 0 &&
               chainId < (BigInteger.One << 256);
    }
}
