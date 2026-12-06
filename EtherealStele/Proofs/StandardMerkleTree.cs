using System;
using System.Collections.Generic;
using Nethereum.ABI;
using Nethereum.Util;

namespace EtherealStele;

/// <summary>Builds Merkle trees compatible with OpenZeppelin's standard-v1 format.</summary>
public sealed class StandardMerkleTree : IMerkleTree
{
    /// <inheritdoc />
    public Hash32 GetRoot(IReadOnlyList<BindingLeaf> leaves)
    {
        var (nodes, _) = Build(leaves);
        return ToHash32(nodes[0]);
    }

    /// <inheritdoc />
    public IReadOnlyList<Hash32> GetProof(IReadOnlyList<BindingLeaf> leaves, int leafIndex)
    {
        ArgumentNullException.ThrowIfNull(leaves);
        if ((uint)leafIndex >= (uint)leaves.Count)
            throw new ArgumentOutOfRangeException(nameof(leafIndex));

        var (nodes, positions) = Build(leaves);
        var proof = new List<Hash32>();
        for (var index = positions[leafIndex]; index > 0; index = (index - 1) / 2)
        {
            var sibling = index % 2 == 0 ? index - 1 : index + 1;
            proof.Add(ToHash32(nodes[sibling]));
        }

        return proof;
    }

    /// <inheritdoc />
    public bool Verify(BindingLeaf leaf, IReadOnlyList<Hash32> proof, Hash32 root)
    {
        if (leaf is null || proof is null || root.Value is null)
            return false;

        try
        {
            var hash = HashLeaf(leaf);
            foreach (var sibling in proof)
            {
                if (sibling.Value is null)
                    return false;

                hash = HashPair(hash, Convert.FromHexString(sibling.Value[2..]));
            }

            return ToHash32(hash) == root;
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException)
        {
            return false;
        }
    }

    private static (byte[][] Nodes, int[] Positions) Build(IReadOnlyList<BindingLeaf> leaves)
    {
        ArgumentNullException.ThrowIfNull(leaves);
        if (leaves.Count == 0)
            throw new ArgumentException("A Merkle tree needs at least one leaf.", nameof(leaves));

        var sorted = new (byte[] Hash, int InputIndex)[leaves.Count];
        for (var i = 0; i < sorted.Length; i++)
            sorted[i] = (HashLeaf(leaves[i]), i);

        Array.Sort(sorted, (left, right) =>
        {
            var order = left.Hash.AsSpan().SequenceCompareTo(right.Hash);
            return order != 0 ? order : left.InputIndex.CompareTo(right.InputIndex);
        });

        // OpenZeppelin packs a complete tree in heap order, with sorted leaves at the end in reverse order.
        var nodes = new byte[checked(2 * leaves.Count - 1)][];
        var positions = new int[leaves.Count];
        for (var i = 0; i < sorted.Length; i++)
        {
            var position = nodes.Length - 1 - i;
            nodes[position] = sorted[i].Hash;
            positions[sorted[i].InputIndex] = position;
        }

        for (var i = leaves.Count - 2; i >= 0; i--)
            nodes[i] = HashPair(nodes[2 * i + 1], nodes[2 * i + 2]);

        return (nodes, positions);
    }

    private static byte[] HashLeaf(BindingLeaf leaf)
    {
        ArgumentNullException.ThrowIfNull(leaf);
        if (leaf.ChainId.Sign < 0 || leaf.TokenId.Sign < 0 ||
            leaf.ChainId.GetBitLength() > 256 || leaf.TokenId.GetBitLength() > 256)
        {
            throw new ArgumentOutOfRangeException(nameof(leaf), "Chain and token IDs must fit in uint256.");
        }

        var encoded = new ABIEncode().GetABIEncoded(
            new ABIValue("uint256", leaf.ChainId),
            new ABIValue("address", new EthAddress(leaf.Contract).Value),
            new ABIValue("uint256", leaf.TokenId),
            new ABIValue("address", new EthAddress(leaf.Device).Value),
            new ABIValue("uint64", leaf.Sequence));
        var keccak = Sha3Keccack.Current;
        return keccak.CalculateHash(keccak.CalculateHash(encoded));
    }

    private static byte[] HashPair(byte[] left, byte[] right)
    {
        if (left.AsSpan().SequenceCompareTo(right) > 0)
            (left, right) = (right, left);

        var pair = new byte[64];
        left.CopyTo(pair, 0);
        right.CopyTo(pair, 32);
        return Sha3Keccack.Current.CalculateHash(pair);
    }

    private static Hash32 ToHash32(byte[] hash) => new(Convert.ToHexStringLower(hash));
}
