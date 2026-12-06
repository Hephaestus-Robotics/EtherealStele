
using System;
using System.Collections.Generic;
using System.Linq;
using System.Numerics;
using EtherealStele;

// Provides tests to verify compatibility with OppenZeppelin's StandardMerkleTree.
internal static class Day3MerkleVectorChecks
{
    // Builds the test tree, then verifies the results.
    public static void Run()
    {
        // Shared device address for all binding leaves.
        var device =
            "0xaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";


        // Defines three binding leaves with distinct contracts and tokenIDs.
        var leaves = new[]
        {
            new BindingLeaf
            {
                ChainId = new BigInteger(31337),
                Contract = "0x1111111111111111111111111111111111111111",
                TokenId = BigInteger.One,
                Device = device,
                Sequence = 1
            },

            new BindingLeaf
            {
                ChainId = new BigInteger(31337),
                Contract = "0x2222222222222222222222222222222222222222",
                TokenId = new BigInteger(2),
                Device = device,
                Sequence = 1
            },

            new BindingLeaf
            {
                ChainId = new BigInteger(31337),
                Contract = "0x3333333333333333333333333333333333333333",
                TokenId = new BigInteger(3),
                Device = device,
                Sequence = 1
            }
        };

        const string expectedRoot =
            "0x2a3ef19c1b569f83e474328df2c3f95d401e37840a26627fa727a3bc122b2384";

        string[][] expectedProofs =
        {
            new[]
            {
                "0xaca0942a835783b9bb2a05d0fb3ab5ea11dee86c88f6208d0bd34a3800f07f37"
            },

            new[]
            {
                "0x970e91fa9a4a9cabe27074b5af8ae4e50603c37d5cdc0d5edc610a1d58d03433",
                "0xdac0156920356bc8b0a584b830a51bc486fe4bb570fedd6b803d27cc8bf5e0c0"
            },

            new[]
            {
                "0x81dbced54f481c9c8a889a86f5adbbe93dae3b9a6517286001d138ffae351b65",
                "0xdac0156920356bc8b0a584b830a51bc486fe4bb570fedd6b803d27cc8bf5e0c0"
            }
        };

        var merkleTree = new StandardMerkleTree();

        Hash32 root = merkleTree.GetRoot(leaves);

        // Compares the generated root against the OpenZeppelin reference value.
        if (!string.Equals(
            root.Value,
            expectedRoot,
            StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Unexpected OpenZeppelin Merkle root: {root.Value}");
        }

        for (int i = 0; i < leaves.Length; i++)
        {
            IReadOnlyList<Hash32> proof =
                merkleTree.GetProof(leaves, i);

            string[] actualProof =
                proof.Select(item => item.Value).ToArray();

            if (!actualProof.SequenceEqual(
                expectedProofs[i],
                StringComparer.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException(
                    $"Unexpected OpenZeppelin Merkle proof for leaf {i}.");
            }

            // Verifies that the generated proof correctly reconstructs the Merkle Tree root.
            if (!merkleTree.Verify(leaves[i], proof, root))
            {
                throw new InvalidOperationException(
                    $"Merkle proof {i} did not verify against its root.");
            }
        }
    }
}
