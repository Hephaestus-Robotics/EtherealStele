using System;
using System.Security.Cryptography;
using Nethereum.Signer;
using Nethereum.Util;
using Org.BouncyCastle.Asn1.Sec;
using Org.BouncyCastle.Crypto.Agreement;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Math;

namespace EtherealStele;

/// <summary>
/// Content key generation, commitment, and ECIES wrapping to key D.
/// </summary>
public static class ContentKeys
{
    private const int KeySize = 32;
    private const int PublicKeySize = 65;
    private const int NonceSize = 12;
    private const int TagSize = 16;
    private const int PrefixSize = 1 + PublicKeySize + NonceSize;
    private const byte Version = 1;
    private static readonly ECDomainParameters Domain = new(SecNamedCurves.GetByName("secp256k1"));

    /// <summary>A new random 256-bit key.</summary>
    public static byte[] Generate()
    {
        return RandomNumberGenerator.GetBytes(KeySize);
    }

    /// <summary>keccak256 of the key.  This is what the contract stores.</summary>
    public static byte[] Hash(ReadOnlySpan<byte> contentKey)
    {
        if (contentKey.Length != KeySize)
            throw new ArgumentException("A content key must contain 32 bytes.", nameof(contentKey));

        return Sha3Keccack.Current.CalculateHash(contentKey.ToArray());
    }

    /// <summary>
    /// Encrypts the key to a buyer's key D (the public key from their Delegation).
    /// Storefront side.
    /// </summary>
    internal static byte[] Wrap(ReadOnlySpan<byte> contentKey, ReadOnlySpan<byte> recipientPublicKey)
    {
        if (contentKey.Length != KeySize)
            throw new ArgumentException("A content key must contain 32 bytes.", nameof(contentKey));

        var ephemeral = EthECKey.GenerateKey();
        var envelope = new byte[PrefixSize + KeySize + TagSize];
        envelope[0] = Version;
        ephemeral.GetPubKey().CopyTo(envelope, 1);
        RandomNumberGenerator.Fill(envelope.AsSpan(1 + PublicKeySize, NonceSize));
        var wrappingKey = DeriveKey(ephemeral, recipientPublicKey, envelope.AsSpan(0, PrefixSize));
        try
        {
            using var cipher = new AesGcm(wrappingKey, TagSize);
            cipher.Encrypt(envelope.AsSpan(1 + PublicKeySize, NonceSize), contentKey,
                envelope.AsSpan(PrefixSize, KeySize), envelope.AsSpan(PrefixSize + KeySize, TagSize),
                envelope.AsSpan(0, PrefixSize));
            return envelope;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(wrappingKey);
        }
    }

    /// <summary>Decrypts a wrapped key with key D. Wallet side.</summary>
    internal static byte[] Unwrap(ReadOnlySpan<byte> envelope, EthECKey keyD)
    {
        if (envelope.Length != PrefixSize + KeySize + TagSize || envelope[0] != Version)
            throw new AssetDecryptionException("Invalid wrapped content key format.");

        try
        {
            var wrappingKey = DeriveKey(keyD, envelope.Slice(1, PublicKeySize), envelope[..PrefixSize]);
            try
            {
                var contentKey = new byte[KeySize];
                using var cipher = new AesGcm(wrappingKey, TagSize);
                cipher.Decrypt(envelope.Slice(1 + PublicKeySize, NonceSize), envelope.Slice(PrefixSize, KeySize),
                    envelope[(PrefixSize + KeySize)..], contentKey, envelope[..PrefixSize]);
                return contentKey;
            }
            finally
            {
                CryptographicOperations.ZeroMemory(wrappingKey);
            }
        }
        catch (Exception ex) when (ex is ArgumentException or CryptographicException)
        {
            throw new AssetDecryptionException("Wrapped content key authentication failed.", ex);
        }
    }

    private static byte[] DeriveKey(EthECKey localKey, ReadOnlySpan<byte> peerKey, ReadOnlySpan<byte> prefix)
    {
        if (peerKey.Length != PublicKeySize || peerKey[0] != 4)
            throw new ArgumentException("Expected an uncompressed secp256k1 public key.", nameof(peerKey));

        var peer = new ECPublicKeyParameters(Domain.Curve.DecodePoint(peerKey.ToArray()), Domain);
        var secret = (byte[])localKey.GetPrivateKeyAsBytes().Clone();
        try
        {
            var agreement = new ECDHBasicAgreement();
            agreement.Init(new ECPrivateKeyParameters(new BigInteger(1, secret), Domain));
            var shared = Org.BouncyCastle.Utilities.BigIntegers.AsUnsignedByteArray(KeySize,
                agreement.CalculateAgreement(peer));
            try
            {
                return HKDF.DeriveKey(HashAlgorithmName.SHA256, shared, KeySize,
                    prefix.ToArray(), "EtherealStele content key v1"u8.ToArray());
            }
            finally
            {
                CryptographicOperations.ZeroMemory(shared);
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
        }
    }
}
