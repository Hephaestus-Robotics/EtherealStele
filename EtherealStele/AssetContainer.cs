using System.IO;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;

namespace EtherealStele;

/// <summary>
/// An encrypted asset bundle: header, AES-GCM ciphertext of a zip payload, and the 16-byte tag.
/// Minter encrypts and writes; Checker reads and decrypts.
/// </summary>
public record AssetContainer(AssetContainerHeader Header, byte[] Ciphertext, byte[] Tag)
{
    public const int CurrentFormatVersion = 1;

    /// <summary>Encrypts a zip payload under <paramref name="contentKey"/>.</summary>
    public static AssetContainer Encrypt(byte[] zipPayload, byte[] contentKey, BigInteger chainId, string contract)
    {
        //
    }

    /// <summary>Checks the key against the header's hash, then decrypts and returns the zip payload.</summary>
    public byte[] Decrypt(byte[] contentKey)
    {
        //
    }

    /// <summary>Serializes the container.</summary>
    public Task WriteAsync(Stream destination, CancellationToken cancellationToken = default)
    {
        //
    }

    /// <summary>Deserializes a container.</summary>
    public static Task<AssetContainer> ReadAsync(Stream source, CancellationToken cancellationToken = default)
    {
        //
    }
}
