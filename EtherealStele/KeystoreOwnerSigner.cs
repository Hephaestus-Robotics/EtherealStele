#nullable enable

using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.Json;
using System.Numerics;
using Nethereum.Signer;

namespace EtherealStele;

// Manages Ethereum private key using encrypted local storage.
public sealed class KeystoreOwnerSigner : IOwnerSigner
{
    private readonly EthECKey _key;

    // Defines the structure and version of the encrypted keystore file.
    private sealed record KeystoreData(
        int Version,
        string Salt,
        string Nonce,
        string Ciphertext,
        string Tag
    );

    // Loads an existing encrypted keystore and initalizes the owner's signing key.
    public KeystoreOwnerSigner(
        string path,
        string password
    )
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(password);

        if (!File.Exists(path))
        {
            throw new FileNotFoundException(
                "Owner keystore was not found.", path);
        }

        byte[] privateKey = ReadKey(path, password);

        try
        {
            _key = new EthECKey(
                privateKey, true);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(
                privateKey);
        }
    }

    // Generates a new owner key then encrypts it and creates a keystore file.
    public static KeystoreOwnerSigner Create(
        string path,
        string password)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(password);

        if (File.Exists(path))
        {
            throw new IOException(
                "A keystore already exists at this path.");
        }

        string? directory =
            Path.GetDirectoryName(
                Path.GetFullPath(path));

        if (directory is not null)
            Directory.CreateDirectory(directory);

        byte[] privateKey =
            RandomNumberGenerator.GetBytes(32);

        try
        {
            var key = new EthECKey(
                privateKey, true);

            WriteKey(path, password, privateKey);

            return new KeystoreOwnerSigner(
                path, password);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(
                privateKey);
        }
    }

    // Returns the Ehtereum address derived from the owner's public key.
    public EthAddress Address =>
        new(_key.GetPublicAddress());

    internal Nethereum.Web3.Accounts.Account CreateTransactionAccount(BigInteger chainId) =>
        new(_key, chainId);

    // Signs a mesage using the owner's private key and the specified chainID.
    public Signed<T> Sign<T>(
        T message,
        BigInteger chainId)
        where T : class
    {
        return SteleSigning.Sign(
            message, chainId, _key);
    }

    // Encrypts a private key and saves the resulting keystore data to disk.
    internal static void WriteKey(
        string path,
        string password,
        byte[] privateKey
    )
    {
        byte[] salt =
            RandomNumberGenerator.GetBytes(16);

        byte[] nonce =
            RandomNumberGenerator.GetBytes(12);

        byte[] ciphertext =
            new byte[privateKey.Length];

        byte[] tag =
            new byte[16];

        byte[] encryptionKey =
            Rfc2898DeriveBytes.Pbkdf2(
                password,
                salt,
                310_000,
                HashAlgorithmName.SHA256,
                32);

        try
        {
            using var aes = new AesGcm(
                encryptionKey, 16);

            aes.Encrypt(
                nonce,
                privateKey,
                ciphertext,
                tag);

            var data = new KeystoreData(
                1,
                Convert.ToBase64String(salt),
                Convert.ToBase64String(nonce),
                Convert.ToBase64String(ciphertext),
                Convert.ToBase64String(tag));

            File.WriteAllText(
                path,
                JsonSerializer.Serialize(
                    data,
                    new JsonSerializerOptions
                    {
                        WriteIndented = true
                    }));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(
                encryptionKey);
        }
    }

    // Decrypts a private key from an existing keystore using the password.
    internal static byte[] ReadKey(
        string path,
        string password
    )
    {
        var data =
            JsonSerializer.Deserialize<KeystoreData>(
                File.ReadAllText(path))
            ?? throw new FormatException(
                "Invalid keystore file.");

        if (data.Version != 1)
            throw new FormatException(
                "Unsupported keystore version.");

        byte[] salt =
            Convert.FromBase64String(data.Salt);

        byte[] nonce =
            Convert.FromBase64String(data.Nonce);

        byte[] ciphertext =
            Convert.FromBase64String(data.Ciphertext);

        byte[] tag =
            Convert.FromBase64String(data.Tag);

        byte[] encryptionKey =
            Rfc2898DeriveBytes.Pbkdf2(
                password,
                salt,
                310_000,
                HashAlgorithmName.SHA256,
                32);

        byte[] privateKey =
            new byte[ciphertext.Length];

        try
        {
            using var aes = new AesGcm(
                encryptionKey, 16
            );

            aes.Decrypt(
                nonce,
                ciphertext,
                tag,
                privateKey
            );

            return privateKey;
        }
        catch (CryptographicException ex)
        {
            CryptographicOperations.ZeroMemory(
                privateKey
            );

            throw new SignatureInvalidException(
                "Incorrect password or corrupted keystore.",
                ex
            );
        }
        finally
        {
            CryptographicOperations.ZeroMemory(
                encryptionKey
            );
        }
    }
}
