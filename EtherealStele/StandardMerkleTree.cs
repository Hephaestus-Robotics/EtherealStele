
using System;
using System.Collections.Generic;
using System.Numerics;
using Nethereum.Util;

namespace EtherealStele;

// Builds OpenZeppelin StandardMerkleTree-compatible trees for binding leaves.
public sealed class StandardMerkleTree : IMerkleTree
{
    // Provides the Keccak-256 hashing algo used by Ethereum.
    private static readonly Sha3Keccack Keccak =
        Sha3Keccack.Current;

    // Stores a hashed leaf alongside its original position.
    private sealed record HashedLeaf(
        int OriginalIndex,
        byte[] Hash);

    // Stores the completed Merkle Tree and node position of original leaves.
    private sealed record BuiltTree(
        byte[][] Nodes,
        int[] LeafNodeIndices);

    // Generates the Merkle Tree Root from a collection of device binding leaves.
    public Hash32 GetRoot(IReadOnlyList<BindingLeaf> leaves)
    {
        var tree = Build(leaves);

        return ToHash32(tree.Nodes[0]);
    }

    // Generates a Merkle proof demonstrating that specific leaf belongs
    // to the tree constructed from the binding leave.s
    public IReadOnlyList<Hash32> GetProof(
        IReadOnlyList<BindingLeaf> leaves,
        int leafIndex)
    {
        ArgumentNullException.ThrowIfNull(leaves);

        if (leafIndex < 0 || leafIndex >= leaves.Count)
            throw new ArgumentOutOfRangeException(nameof(leafIndex));

        var tree = Build(leaves);

        var proof = new List<Hash32>();

        int currentIndex =
            tree.LeafNodeIndices[leafIndex];

        while (currentIndex > 0)
        {
            int siblingIndex = currentIndex % 2 == 1
                ? currentIndex + 1
                : currentIndex - 1;

            proof.Add(ToHash32(tree.Nodes[siblingIndex]));

            currentIndex = (currentIndex - 1) / 2;
        }

        return proof.AsReadOnly();
    }

    // Verifies that a binding leaf belongs to a Merkle Tree by 
    // recreating the root from the leaf and its proof.
    public bool Verify(
        BindingLeaf leaf,
        IReadOnlyList<Hash32> proof,
        Hash32 root)
    {
        if (leaf is null || proof is null)
            return false;

        try
        {
            byte[] currentHash = HashLeaf(leaf);

            foreach (Hash32 sibling in proof)
            {
                currentHash = HashPair(
                    currentHash,
                    ReadHash(sibling));
            }

            return currentHash.AsSpan()
                .SequenceEqual(ReadHash(root));
        }
        catch (Exception ex) when (
            ex is ArgumentException ||
            ex is FormatException ||
            ex is OverflowException)
        {
            return false;
        }
    }

    // Builds the Merkle Tree from the binding leaves.
    private static BuiltTree Build(
        IReadOnlyList<BindingLeaf> leaves)
    {
        ArgumentNullException.ThrowIfNull(leaves);

        if (leaves.Count == 0)
        {
            throw new ArgumentException(
                "A Merkle tree requires at least one leaf.",
                nameof(leaves));
        }

        var hashedLeaves =
            new List<HashedLeaf>(leaves.Count);

        for (int i = 0; i < leaves.Count; i++)
        {
            if (leaves[i] is null)
            {
                throw new ArgumentException(
                    $"Leaf {i} is null.",
                    nameof(leaves));
            }

            hashedLeaves.Add(
                new HashedLeaf(i, HashLeaf(leaves[i])));
        }

        // OpenZeppelin sorts leaves by their hash.
        // OriginalIndex preserves input order when hashes are equal.
        hashedLeaves.Sort((left, right) =>
        {
            int comparison = CompareBytes(
                left.Hash,
                right.Hash);

            return comparison != 0
                ? comparison
                : left.OriginalIndex.CompareTo(right.OriginalIndex);
        });

        int nodeCount = checked((leaves.Count * 2) - 1);

        var nodes = new byte[nodeCount][];

        var leafNodeIndices = new int[leaves.Count];

        // Place the sorted leaves at the bottom of the tree.
        for (int sortedIndex = 0;
             sortedIndex < hashedLeaves.Count;
             sortedIndex++)
        {
            int nodeIndex =
                nodeCount - 1 - sortedIndex;

            HashedLeaf entry = hashedLeaves[sortedIndex];

            nodes[nodeIndex] = entry.Hash;

            leafNodeIndices[entry.OriginalIndex] =
                nodeIndex;
        }

        // Build internal nodes from the bottom up.
        for (int nodeIndex =
             nodeCount - leaves.Count - 1;
             nodeIndex >= 0;
             nodeIndex--)
        {
            byte[] left =
                nodes[(nodeIndex * 2) + 1];

            byte[] right =
                nodes[(nodeIndex * 2) + 2];

            nodes[nodeIndex] =
                HashPair(left, right);
        }

        return new BuiltTree(
            nodes,
            leafNodeIndices);
    }

    private static byte[] HashLeaf(BindingLeaf leaf)
    {
        ArgumentNullException.ThrowIfNull(leaf);

        // Each static ABI value occupies 32 bytes.
        byte[] encoded = new byte[32 * 5];

        WriteUInt256(
            leaf.ChainId,
            encoded,
            0,
            nameof(leaf.ChainId));

        WriteAddress(
            leaf.Contract,
            encoded,
            32);

        WriteUInt256(
            leaf.TokenId,
            encoded,
            64,
            nameof(leaf.TokenId));

        WriteAddress(
            leaf.Device,
            encoded,
            96);

        WriteUInt256(
            new BigInteger(leaf.Sequence),
            encoded,
            128,
            nameof(leaf.Sequence));

        // OpenZeppelin StandardMerkleTree:
        // keccak256(bytes.concat(keccak256(abi.encode(...))))

        byte[] firstHash =
            Keccak.CalculateHash(encoded);

        return Keccak.CalculateHash(firstHash);
    }

    // Hashes two Merkle Tree nodes after sorting them by their byte value.
    private static byte[] HashPair(
        byte[] left,
        byte[] right)
    {
        byte[] input = new byte[64];

        // OpenZeppelin hashes sorted pairs.
        if (CompareBytes(left, right) <= 0)
        {
            Buffer.BlockCopy(left, 0, input, 0, 32);
            Buffer.BlockCopy(right, 0, input, 32, 32);
        }
        else
        {
            Buffer.BlockCopy(right, 0, input, 0, 32);
            Buffer.BlockCopy(left, 0, input, 32, 32);
        }

        return Keccak.CalculateHash(input);
    }

    // Encodes a nonnegative integer as a 32 byte unsigned big endian value. 
    private static void WriteUInt256(
        BigInteger value,
        byte[] destination,
        int offset,
        string parameterName)
    {
        if (value.Sign < 0 ||
            value >= (BigInteger.One << 256))
        {
            throw new ArgumentOutOfRangeException(
                parameterName,
                "The value must fit in uint256.");
        }

        byte[] raw = value.ToByteArray(
            isUnsigned: true,
            isBigEndian: true);

        if (raw.Length > 32)
        {
            throw new ArgumentOutOfRangeException(
                parameterName,
                "The value must fit in uint256.");
        }

        Buffer.BlockCopy(
            raw,
            0,
            destination,
            offset + 32 - raw.Length,
            raw.Length);
    }

    // Encodes a Etheereum address as a 32 byte ABI value.
    private static void WriteAddress(
        string value,
        byte[] destination,
        int offset)
    {
        var address = new EthAddress(value);

        byte[] raw = Convert.FromHexString(
            address.Value[2..]);

        // Addresses are left-padded to 32 bytes.
        Buffer.BlockCopy(
            raw,
            0,
            destination,
            offset + 12,
            20);
    }


    // 32 byte hash -> Hash32
    private static Hash32 ToHash32(byte[] value)
    {
        return new Hash32(
            "0x" + Convert.ToHexStringLower(value));
    }

    // Hash32 -> 32 byte hash
    private static byte[] ReadHash(Hash32 value)
    {
        return Convert.FromHexString(
            new Hash32(value.Value).Value[2..]);
    }

    // Compares 2 byte arrays 
    private static int CompareBytes(
        byte[] left,
        byte[] right)
    {
        for (int i = 0; i < left.Length; i++)
        {
            int comparison =
                left[i].CompareTo(right[i]);

            if (comparison != 0)
                return comparison;
        }

        return 0;
    }
}
