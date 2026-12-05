using System.Numerics;

namespace EtherealStele;

/// <summary>
/// Unencrypted header of an asset container. Serialized and passed to AES-GCM as
/// associated data, so tampering with it breaks decryption.
/// </summary>
/// <param name="FormatVersion">Version of the serialized container format.</param>
/// <param name="ChainId">Chain that hosts the product's license contract.</param>
/// <param name="Contract">Address of the product's license contract.</param>
/// <param name="ProductId">The product within that contract.</param>
/// <param name="ContentKeyHash">Must match the product's on-chain content key hash.</param>
/// <param name="Nonce">12-byte AES-GCM nonce, unique per container.</param>
public record AssetContainerHeader(
    int FormatVersion,
    BigInteger ChainId,
    EthAddress Contract,
    ProductId ProductId,
    byte[] ContentKeyHash,
    byte[] Nonce);
