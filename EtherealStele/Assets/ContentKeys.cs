using System;
using Nethereum.Signer;

namespace EtherealStele;

/// <summary>
/// Content key generation, commitment, and ECIES wrapping to key D.
/// </summary>
internal static class ContentKeys
{
    /// <summary>A new random 256-bit key.</summary>
    public static byte[] Generate()
    {
        throw new NotImplementedException();
    }

    /// <summary>keccak256 of the key.  This is what the contract stores.</summary>
    public static byte[] Hash(byte[] contentKey)
    {
        throw new NotImplementedException();
    }

    /// <summary>
    /// Encrypts the key to a buyer's key D (the public key from their Delegation).
    /// Storefront side.
    /// </summary>
    public static byte[] Wrap(byte[] contentKey, byte[] recipientPublicKey)
    {
        throw new NotImplementedException();
    }

    /// <summary>Decrypts a wrapped key with key D. Wallet side.</summary>
    public static byte[] Unwrap(byte[] envelope, EthECKey keyD)
    {
        throw new NotImplementedException();
    }
}
