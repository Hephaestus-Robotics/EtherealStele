#:project ../EtherealStele/EtherealStele.csproj
#:property PublishAot=false
using EtherealStele;

// Generated with @openzeppelin/merkle-tree 1.0.8, using the default sorted leaves.
// StandardMerkleTree.of(values, ["uint256", "address", "uint256", "address", "uint64"])
int[] tokenIds = [9, 1, 7, 4, 2];
var leaves = tokenIds.Select((tokenId, index) => new BindingLeaf
{
    ChainId = 31337,
    Contract = "0x" + new string('1', 40),
    TokenId = tokenId,
    Device = "0x" + new string('2', 40),
    Sequence = (ulong)index + 1
}).ToArray();

var tree = new StandardMerkleTree();
var expectedRoot = new Hash32("641284f0c2ac41ab0b3108f7614cda64a8c91a1d9a12566aac26a38d164bde2f");
Hash32[] expectedProof =
[
    new("35e84f93fcda2306bbdbc277787bd86aed09146b0c4fa78a3f1619c02578db9b"),
    new("e6a69b47d2533b905b19f38d52543eaa397606a34e2d360992715fa6513de0d3"),
    new("d4790bda6bc7862fad129948a3034bb2bd1419cd6f7184174909c83d5b8def7a")
];

Check(tree.GetRoot(leaves) == expectedRoot, "OpenZeppelin root");
Check(tree.GetRoot(leaves.Reverse().ToArray()) == expectedRoot, "input order independence");
Check(tree.GetProof(leaves, 2).SequenceEqual(expectedProof), "OpenZeppelin proof");
for (var i = 0; i < leaves.Length; i++)
    Check(tree.Verify(leaves[i], tree.GetProof(leaves, i), expectedRoot), $"proof for leaf {i}");

Check(!tree.Verify(leaves[0], expectedProof, expectedRoot), "reject proof for another leaf");
Check(!tree.Verify(leaves[2], [default], expectedRoot), "reject malformed proof");
Check(tree.GetProof([leaves[0]], 0).Count == 0 &&
    tree.Verify(leaves[0], [], tree.GetRoot([leaves[0]])), "single leaf");
Console.WriteLine("OpenZeppelin Merkle vector checks passed.");

static void Check(bool condition, string name)
{
    if (!condition)
        throw new InvalidOperationException($"Merkle check failed: {name}");
}
