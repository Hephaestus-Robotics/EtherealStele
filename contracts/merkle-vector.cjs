// Imports OpenZeppelin's StandardMerkleTree.
const { StandardMerkleTree } = require("@openzeppelin/merkle-tree");

// Defines the device address shared by the 3 binding leaves.
const device =
  "0xaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa";

  // Defines the Merkle tree leaves.
  // All the leaves have chainID, contract address, tokenID,
  // device address, and binding sequence #.
const values = [
  [
    "31337",
    "0x1111111111111111111111111111111111111111",
    "1",
    device,
    "1"
  ],
  [
    "31337",
    "0x2222222222222222222222222222222222222222",
    "2",
    device,
    "1"
  ],
  [
    "31337",
    "0x3333333333333333333333333333333333333333",
    "3",
    device,
    "1"
  ]
];

// Generate a StandardMerkelTree.
// Should be noted OpenZeppelin encodes and hashes every leaf
// before the tree is created.
const tree = StandardMerkleTree.of(
  values,
  [
    "uint256",
    "address",
    "uint256",
    "address",
    "uint64"
  ]
);

const expectedRoot =
  "0x2a3ef19c1b569f83e474328df2c3f95d401e37840a26627fa727a3bc122b2384";

const expectedProofs = [
  [
    "0xaca0942a835783b9bb2a05d0fb3ab5ea11dee86c88f6208d0bd34a3800f07f37"
  ],
  [
    "0x970e91fa9a4a9cabe27074b5af8ae4e50603c37d5cdc0d5edc610a1d58d03433",
    "0xdac0156920356bc8b0a584b830a51bc486fe4bb570fedd6b803d27cc8bf5e0c0"
  ],
  [
    "0x81dbced54f481c9c8a889a86f5adbbe93dae3b9a6517286001d138ffae351b65",
    "0xdac0156920356bc8b0a584b830a51bc486fe4bb570fedd6b803d27cc8bf5e0c0"
  ]
];


// Verifies that the Merkle root matches the expected root.
if (tree.root.toLowerCase() !== expectedRoot.toLowerCase()) {
  throw new Error(`Unexpected root: ${tree.root}`);
}

// Verifies that the Merkle proof for each leaf is what is expected.
for (let i = 0; i < values.length; i++) {
  const proof = tree.getProof(i);

  if (
    JSON.stringify(proof.map(x => x.toLowerCase())) !==
    JSON.stringify(expectedProofs[i].map(x => x.toLowerCase()))
  ) {
    throw new Error(
      `Unexpected proof for leaf ${i}: ${JSON.stringify(proof)}`
    );
  }
}

// Prints the Merkle root and the 3 proofs.
console.log(
  JSON.stringify(
    {
      root: tree.root,
      proofs: values.map((_, i) => tree.getProof(i))
    },
    null,
    2
  )
);
