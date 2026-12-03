using System.Numerics;

namespace EtherealStele;

/// <summary>
/// Unencrypted header of an asset container. Serialized and passed to AES-GCM as
/// associated data, so tampering with it breaks decryption.
/// </summary>
/// <param name="ContentKeyHash">Must match the contract's on-chain content key hash.</param>
/// <param name="Nonce">12-byte AES-GCM nonce, unique per container.</param>
public record AssetContainerHeader(
    int FormatVersion,
    BigInteger ChainId,
    string Contract,
    byte[] ContentKeyHash,
    byte[] Nonce);
