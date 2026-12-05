using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;

namespace EtherealStele;

/// <summary>Identifies the chain the library is connected to.</summary>
public interface IChainClient
{
    /// <summary>Reads the chain ID from the configured endpoint.</summary>
    Task<BigInteger> GetChainIdAsync(CancellationToken cancellationToken = default);
}

/// <summary>Provides reads and writes for a developer's license contract.</summary>
public interface ILicenseContract
{
    /// <summary>Registers a product with the specified contract.</summary>
    Task<Hash32> RegisterProductAsync(EthAddress contract, ProductInfo product,
        CancellationToken cancellationToken = default);

    /// <summary>Reads a registered product.</summary>
    Task<ProductInfo> GetProductAsync(EthAddress contract, ProductId productId,
        CancellationToken cancellationToken = default);

    /// <summary>Reads the token and its current owner and metadata URI.</summary>
    Task<LicenseInfo> GetLicenseAsync(LicenseRef license, CancellationToken cancellationToken = default);

    /// <summary>Reads the current on-chain owner of the token.</summary>
    Task<EthAddress> GetOwnerAsync(LicenseRef license, CancellationToken cancellationToken = default);

    /// <summary>Mints a token and returns the confirmed transaction and license reference.</summary>
    Task<MintResult> MintAsync(EthAddress contract, MintRequest request, CancellationToken cancellationToken = default);
}

/// <summary>Issues new licenses from a developer's license contract.</summary>
public interface ILicenseIssuer
{
    /// <summary>Mints one license for the requested product and recipient.</summary>
    Task<MintResult> MintAsync(EthAddress contract, MintRequest request, CancellationToken cancellationToken = default);
}

/// <summary>Reads license and product information for consumers.</summary>
public interface ILicenseQuery
{
    /// <summary>Reads the token and its current owner and metadata URI.</summary>
    Task<LicenseInfo> GetLicenseAsync(LicenseRef license, CancellationToken cancellationToken = default);

    /// <summary>Reads the configuration of a registered product.</summary>
    Task<ProductInfo> GetProductAsync(EthAddress contract, ProductId productId,
        CancellationToken cancellationToken = default);
}

/// <summary>Signs EtherealStele typed messages using a key held by the implementation.</summary>
public interface ISteleSigner
{
    /// <summary>The address controlled by the signing key.</summary>
    EthAddress Address { get; }

    /// <summary>Signs a supported EIP-712 message in the domain for the given chain.</summary>
    Signed<T> Sign<T>(T message, BigInteger chainId) where T : class;
}

/// <summary>Signs delegations and binding batches with the license owner's key.</summary>
public interface IOwnerSigner : ISteleSigner
{
}

/// <summary>Manages the locally stored delegate key.</summary>
public interface IDelegateKeyStore
{
    /// <summary>Opens the existing delegate signer or creates a key if necessary.</summary>
    ISteleSigner GetOrCreateSigner();

    /// <summary>Returns the delegate public key for delegation and content-key wrapping.</summary>
    ReadOnlyMemory<byte> GetPublicKey();
}

/// <summary>Issues and verifies owner authorization for delegate keys.</summary>
public interface IDelegationService
{
    /// <summary>Creates a delegation for the supplied addresses, public key, and validity window.</summary>
    Delegation Create(EthAddress owner, EthAddress delegateAddress, ReadOnlyMemory<byte> delegatePublicKey,
        DateTimeOffset issuedAt, DateTimeOffset expiresAt);

    /// <summary>Signs a delegation with the owner key.</summary>
    Signed<Delegation> Sign(Delegation delegation, BigInteger chainId, IOwnerSigner owner);

    /// <summary>Checks the owner's signature and the delegation's validity at the given time.</summary>
    VerificationFailure Verify(Signed<Delegation> delegation, BigInteger chainId, DateTimeOffset now);
}

/// <summary>Builds and verifies standard Merkle trees over binding leaves.</summary>
public interface IMerkleTree
{
    /// <summary>Computes the root of the given binding leaves.</summary>
    Hash32 GetRoot(IReadOnlyList<BindingLeaf> leaves);

    /// <summary>Computes a proof for the leaf at the given index.</summary>
    IReadOnlyList<Hash32> GetProof(IReadOnlyList<BindingLeaf> leaves, int leafIndex);

    /// <summary>Checks that the proof links the leaf to the root.</summary>
    bool Verify(BindingLeaf leaf, IReadOnlyList<Hash32> proof, Hash32 root);
}

/// <summary>Creates and verifies owner-signed device bindings.</summary>
public interface IDeviceBindingService
{
    /// <summary>Signs one batch and returns a proof for each leaf.</summary>
    IReadOnlyList<DeviceBinding> Bind(IReadOnlyList<BindingLeaf> leaves, BigInteger chainId, IOwnerSigner owner);

    /// <summary>Checks the binding proof and the owner's signature.</summary>
    VerificationFailure Verify(DeviceBinding binding, BigInteger chainId, string expectedOwner);
}

/// <summary>Issues short-lived attestations using the delegate key.</summary>
public interface IAttestationIssuer
{
    /// <summary>Signs an attestation for a binding and a specified lifetime.</summary>
    Signed<BindingAttestation> Issue(DeviceBinding binding, string owner, ISteleSigner keyD, TimeSpan lifetime);
}

/// <summary>Checks a license, its current owner, and the proof of device binding.</summary>
public interface ILicenseVerifier
{
    /// <summary>Creates a fresh, short-lived challenge for the license.</summary>
    DeviceChallenge CreateChallenge(LicenseRef license);

    /// <summary>Verifies the license and the signed challenge response.</summary>
    Task<VerificationResult> VerifyAsync(LicenseRef license, Signed<Delegation> delegation,
        DeviceBinding binding, Signed<BindingAttestation> attestation, Signed<DeviceChallenge> challengeResponse,
        CancellationToken cancellationToken = default);
}

/// <summary>Renders a license certificate from a developer template.</summary>
public interface ICertificateRenderer
{
    /// <summary>Returns the populated SVG certificate.</summary>
    string Render(CertificateTemplate template, CertificateData data);
}

/// <summary>Wraps and unwraps content keys for delegates.</summary>
public interface IContentKeyWrapper
{
    /// <summary>Encrypts a content key for the delegate's public key.</summary>
    WrappedContentKey Wrap(ReadOnlyMemory<byte> contentKey, ReadOnlyMemory<byte> delegatePublicKey);

    /// <summary>Decrypts a wrapped content key using the locally held delegate key.</summary>
    byte[] Unwrap(WrappedContentKey wrappedKey);
}

/// <summary>Produces encrypted asset containers.</summary>
public interface IAssetPackager
{
    /// <summary>Encrypts the supplied ZIP payload using the product's content key.</summary>
    AssetContainer Package(BigInteger chainId, EthAddress contract, ProductId productId,
        ReadOnlyMemory<byte> zipPayload, ReadOnlyMemory<byte> contentKey);
}

/// <summary>Authenticates and decrypts an asset container.</summary>
public interface IAssetDecryptor
{
    /// <summary>Returns the decrypted ZIP payload after authenticating the container.</summary>
    byte[] Decrypt(AssetContainer container, ReadOnlyMemory<byte> contentKey);
}
