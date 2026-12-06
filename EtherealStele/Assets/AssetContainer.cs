using System;
using System.Buffers.Binary;
using System.IO;
using System.Numerics;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace EtherealStele;

/// <summary>
/// An encrypted asset bundle: header, AES-GCM ciphertext of a zip payload, and the 16-byte tag.
/// Minter encrypts and writes; Checker reads and decrypts.
/// </summary>
public record AssetContainer(AssetContainerHeader Header, byte[] Ciphertext, byte[] Tag)
{
    /// <summary>The container format version emitted by the packager.</summary>
    public const int CurrentFormatVersion = 1;
    private const int HeaderSize = 140;
    private const int CommitmentOffset = 92;
    private const int NonceOffset = 124;
    private const int LengthOffset = 136;
    private const int TagSize = 16;
    private const int MaxPayloadSize = 256 * 1024 * 1024;

    /// <summary>Encrypts a zip payload under <paramref name="contentKey"/>.</summary>
    public static AssetContainer Encrypt(byte[] zipPayload, byte[] contentKey, BigInteger chainId,
        EthAddress contract, ProductId productId)
    {
        ArgumentNullException.ThrowIfNull(zipPayload);
        ArgumentNullException.ThrowIfNull(contentKey);
        return EncryptCore(zipPayload, contentKey, chainId, contract, productId);
    }

    internal static AssetContainer EncryptCore(ReadOnlySpan<byte> zipPayload, ReadOnlySpan<byte> contentKey,
        BigInteger chainId, EthAddress contract, ProductId productId)
    {
        var header = new AssetContainerHeader(CurrentFormatVersion, chainId, contract, productId,
            ContentKeys.Hash(contentKey), RandomNumberGenerator.GetBytes(12));
        var associatedData = EncodeHeader(header, zipPayload.Length);
        var ciphertext = new byte[zipPayload.Length];
        var tag = new byte[TagSize];
        using var aes = new AesGcm(contentKey, TagSize);
        aes.Encrypt(associatedData.AsSpan(NonceOffset, 12), zipPayload, ciphertext, tag, associatedData);
        return new AssetContainer(header, ciphertext, tag);
    }

    /// <summary>Checks the key against the header's hash, then decrypts and returns the zip payload.</summary>
    public byte[] Decrypt(byte[] contentKey)
    {
        ArgumentNullException.ThrowIfNull(contentKey);
        return DecryptCore(contentKey);
    }

    internal byte[] DecryptCore(ReadOnlySpan<byte> contentKey)
    {
        try
        {
            var associatedData = EncodeHeader(Header, Ciphertext?.Length ?? -1);
            if (Tag is not { Length: TagSize } ||
                !CryptographicOperations.FixedTimeEquals(ContentKeys.Hash(contentKey),
                    associatedData.AsSpan(CommitmentOffset, 32)))
                throw new AssetDecryptionException("The content key or authentication tag is invalid.");

            var plaintext = new byte[Ciphertext.Length];
            using var aes = new AesGcm(contentKey, TagSize);
            aes.Decrypt(associatedData.AsSpan(NonceOffset, 12), Ciphertext, Tag, plaintext, associatedData);
            return plaintext;
        }
        catch (Exception ex) when (ex is CryptographicException or ArgumentException or FormatException)
        {
            throw new AssetDecryptionException("Asset authentication failed.", ex);
        }
    }

    /// <summary>Serializes the container.</summary>
    public async Task WriteAsync(Stream destination, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(destination);
        var header = EncodeHeader(Header, Ciphertext?.Length ?? -1);
        if (Tag is not { Length: TagSize })
            throw new FormatException("Invalid asset authentication tag length.");

        await destination.WriteAsync(header, cancellationToken).ConfigureAwait(false);
        await destination.WriteAsync(Ciphertext, cancellationToken).ConfigureAwait(false);
        await destination.WriteAsync(Tag, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Deserializes a container.</summary>
    public static async Task<AssetContainer> ReadAsync(Stream source, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        var bytes = new byte[HeaderSize];
        await source.ReadExactlyAsync(bytes, cancellationToken).ConfigureAwait(false);
        if (!bytes.AsSpan(0, 4).SequenceEqual("STLE"u8) ||
            BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(4, 4)) != CurrentFormatVersion)
            throw new FormatException("Unknown asset container format.");

        var length = BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(LengthOffset, 4));
        ValidateLength(length);
        if (source.CanSeek && source.Length - source.Position < length + TagSize)
            throw new EndOfStreamException("The asset ciphertext or authentication tag is truncated.");

        var chainId = new BigInteger(bytes.AsSpan(8, 32), isUnsigned: true, isBigEndian: true);
        if (chainId.IsZero)
            throw new FormatException("Invalid asset chain ID.");

        var header = new AssetContainerHeader(CurrentFormatVersion, chainId,
            new EthAddress(Convert.ToHexString(bytes.AsSpan(40, 20))),
            new ProductId(new BigInteger(bytes.AsSpan(60, 32), isUnsigned: true, isBigEndian: true)),
            bytes[CommitmentOffset..NonceOffset], bytes[NonceOffset..LengthOffset]);
        var ciphertext = new byte[length];
        var tag = new byte[TagSize];
        await source.ReadExactlyAsync(ciphertext, cancellationToken).ConfigureAwait(false);
        await source.ReadExactlyAsync(tag, cancellationToken).ConfigureAwait(false);
        return new AssetContainer(header, ciphertext, tag);
    }

    private static byte[] EncodeHeader(AssetContainerHeader header, int length)
    {
        ValidateLength(length);
        if (header is null || header.FormatVersion != CurrentFormatVersion || header.ChainId.Sign <= 0 ||
            header.ChainId.GetBitLength() > 256 || header.Contract.Value is null ||
            header.ContentKeyHash is not { Length: 32 } || header.Nonce is not { Length: 12 })
            throw new FormatException("Invalid asset container header.");

        var bytes = new byte[HeaderSize];
        "STLE"u8.CopyTo(bytes);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(4, 4), header.FormatVersion);
        WriteUInt256(bytes.AsSpan(8, 32), header.ChainId);
        Convert.FromHexString(header.Contract.Value[2..]).CopyTo(bytes, 40);
        WriteUInt256(bytes.AsSpan(60, 32), header.ProductId.Value);
        header.ContentKeyHash.CopyTo(bytes, CommitmentOffset);
        header.Nonce.CopyTo(bytes, NonceOffset);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(LengthOffset, 4), length);
        return bytes;
    }

    private static void WriteUInt256(Span<byte> destination, BigInteger value)
    {
        var size = value.GetByteCount(isUnsigned: true);
        value.TryWriteBytes(destination[(32 - size)..], out _, isUnsigned: true, isBigEndian: true);
    }

    private static void ValidateLength(int length)
    {
        if (length < 0 || length > MaxPayloadSize)
            throw new FormatException("Asset payload length exceeds the supported bounds.");
    }
}
