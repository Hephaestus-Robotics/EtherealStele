#nullable enable

using System;
using System.IO;
using System.Security.Cryptography;
using System.Numerics;
using Nethereum.Signer;

namespace EtherealStele;

// Provides the creation, storage, and retrieval of a delegeate's signing key.
public sealed class DelegateKeyStore : IDelegateKeyStore
{
    private readonly string _path;
    private readonly string _password;

    private EthECKey? _key;

    // Initializes the key store with a file path and encryption password.
    public DelegateKeyStore(
        string path,
        string password)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentException.ThrowIfNullOrWhiteSpace(password);

        _path = Path.GetFullPath(path);
        _password = password;
    }

    // Retrieves the existing delegate signer or creates and stores a new one
    // if one doesn't exist.
    public ISteleSigner GetOrCreateSigner() => LoadSigner(create: true);

    /// <summary>Unlocks the existing delegate key without creating a new identity.</summary>
    public ISteleSigner OpenSigner() => LoadSigner(create: false);

    private ISteleSigner LoadSigner(bool create)
    {
        if (_key is null)
        {
            if (File.Exists(_path))
            {
                byte[] privateKey =
                    KeystoreOwnerSigner.ReadKey(
                        _path, _password);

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
            else
            {
                if (!create)
                    throw new FileNotFoundException("Delegate keystore was not found.", _path);

                string? directory =
                    Path.GetDirectoryName(_path);

                if (directory is not null)
                    Directory.CreateDirectory(directory);

                byte[] privateKey =
                    RandomNumberGenerator.GetBytes(32);

                try
                {
                    _key = new EthECKey(
                        privateKey, true);

                    KeystoreOwnerSigner.WriteKey(
                        _path,
                        _password,
                        privateKey);
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(
                        privateKey);
                }
            }
        }

        return new DelegateSigner(_key);
    }

    // Retrieves the public key associated with the delegate's signing key.
    public ReadOnlyMemory<byte> GetPublicKey()
    {
        var signer = GetOrCreateSigner();

        return ((DelegateSigner)signer).PublicKey;
    }


    internal byte[] UnwrapContentKey(ReadOnlySpan<byte> envelope)
    {
        var signer = (DelegateSigner)GetOrCreateSigner();
        return signer.UnwrapContentKey(envelope);
    }

    // provides signing functionality using the delegates Ethereum Key.
    private sealed class DelegateSigner : ISteleSigner
    {
        private readonly EthECKey _key;

        public DelegateSigner(EthECKey key)
        {
            _key = key;
        }

        public EthAddress Address =>
            new(_key.GetPublicAddress());

        public byte[] PublicKey =>
            _key.GetPubKey();

        internal byte[] UnwrapContentKey(ReadOnlySpan<byte> envelope) => ContentKeys.Unwrap(envelope, _key);

        public Signed<T> Sign<T>(
            T message,
            BigInteger chainId)
            where T : class
        {
            return SteleSigning.Sign(
                message,
                chainId,
                _key);
        }
    }
}
