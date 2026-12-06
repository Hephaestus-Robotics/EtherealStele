
#nullable enable

using System;
using System.Numerics;

namespace EtherealStele;

// Issues delegate signed binding attestations with a maximum validity of 24 hrs.
public sealed class AttestationIssuer : IAttestationIssuer
{
    public static readonly TimeSpan DefaultLifetime =
        TimeSpan.FromHours(24);

    private readonly IMerkleTree _merkleTree;
    private readonly TimeProvider _timeProvider;

    // Initializes the attestation issuer with the specified Merkle tree and time provider.
    public AttestationIssuer(
        IMerkleTree? merkleTree = null,
        TimeProvider? timeProvider = null)
    {
        _merkleTree = merkleTree ?? new StandardMerkleTree();
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    // Issues a delegate signed attestation using the 24 hr period.
    public Signed<BindingAttestation> Issue(
        DeviceBinding binding,
        string owner,
        ISteleSigner keyD)
    {
        return Issue(
            binding,
            owner,
            keyD,
            DefaultLifetime);
    }

    // Validates a device binding and issues a delegate signed attestation.
    public Signed<BindingAttestation> Issue(
        DeviceBinding binding,
        string owner,
        ISteleSigner keyD,
        TimeSpan lifetime)
    {
        ArgumentNullException.ThrowIfNull(binding);
        ArgumentNullException.ThrowIfNull(keyD);

        if (lifetime <= TimeSpan.Zero ||
            lifetime > DefaultLifetime)
        {
            throw new ArgumentOutOfRangeException(
                nameof(lifetime),
                "An attestation must have a positive lifetime no longer than 24 hours.");
        }

        BindingLeaf leaf = binding.Leaf ??
            throw new ArgumentException(
                "The device binding has no leaf.",
                nameof(binding));

        Signed<BindingBatch> signedBatch = binding.Batch ??
            throw new ArgumentException(
                "The device binding has no signed batch.",
                nameof(binding));

        BindingBatch batch = signedBatch.Message ??
            throw new ArgumentException(
                "The device binding batch has no message.",
                nameof(binding));

        if (binding.Proof is null)
        {
            throw new ArgumentException(
                "The device binding has no Merkle proof.",
                nameof(binding));
        }

        if (leaf.ChainId <= 0 ||
            leaf.ChainId >= (BigInteger.One << 256))
        {
            throw new ArgumentException(
                "The binding has an invalid chain ID.",
                nameof(binding));
        }

        var ownerAddress = new EthAddress(owner);
        var deviceAddress = new EthAddress(leaf.Device);

        if (deviceAddress != new EthAddress(batch.Device))
        {
            throw new ArgumentException(
                "The leaf device does not match the signed batch device.",
                nameof(binding));
        }

        if (batch.LeafCount == 0 ||
            batch.Root is not { Length: 32 })
        {
            throw new ArgumentException(
                "The signed binding batch is incomplete.",
                nameof(binding));
        }

        // Convert the proof to Hash32 values.
        var proof = new Hash32[binding.Proof.Count];

        for (int i = 0; i < binding.Proof.Count; i++)
        {
            byte[] item = binding.Proof[i];

            if (item is not { Length: 32 })
            {
                throw new ArgumentException(
                    "The binding contains an invalid Merkle proof node.",
                    nameof(binding));
            }

            proof[i] = new Hash32(
                "0x" + Convert.ToHexStringLower(item));
        }

        var root = new Hash32(
            "0x" + Convert.ToHexStringLower(batch.Root));

        // Doesn't issue an attestation for an invalid binding.
        if (!_merkleTree.Verify(leaf, proof, root))
        {
            throw new ArgumentException(
                "The binding's Merkle proof is invalid.",
                nameof(binding));
        }

        // Verifies that the supplied owner signed the batch.
        if (SteleSigning.RecoverSigner(
            signedBatch,
            leaf.ChainId) != ownerAddress)
        {
            throw new SignatureInvalidException(
                "The binding batch was not signed by the supplied owner.");
        }

        // Creates the validity window.
        DateTimeOffset now =
            _timeProvider.GetUtcNow();

        long issuedAt = now.ToUnixTimeSeconds();

        if (issuedAt < 0)
        {
            throw new InvalidOperationException(
                "The system clock is before the Unix epoch.");
        }

        DateTimeOffset expires = now.Add(lifetime);

        long expiresAt = expires.ToUnixTimeSeconds();

        if (expiresAt <= issuedAt)
        {
            throw new ArgumentOutOfRangeException(
                nameof(lifetime),
                "The lifetime must span at least one Unix second.");
        }

        // Constructs the delegate's attestation.
        var message = new BindingAttestation
        {
            Contract = new EthAddress(leaf.Contract).Value,

            TokenId = leaf.TokenId,

            Owner = ownerAddress.Value,

            Device = deviceAddress.Value,

            Sequence = leaf.Sequence,

            IssuedAt = (ulong)issuedAt,

            ExpiresAt = (ulong)expiresAt
        };

        // Signs the attestation usinhg the delegate's private key.
        Signed<BindingAttestation> signed =
            keyD.Sign(message, leaf.ChainId) ??
            throw new SignatureInvalidException(
                "The delegate signer did not return a signed attestation.");

        if (signed.Message is null ||
            SteleSigning.RecoverSigner(
                signed,
                leaf.ChainId) != keyD.Address)
        {
            throw new SignatureInvalidException(
                "The attestation was not signed by the supplied delegate key.");
        }

        return signed;
    }
}
