#nullable enable

using System;
using System.Numerics;

namespace EtherealStele;

/// <summary>Packages ZIP payloads into authenticated asset containers.</summary>
public sealed class AssetPackager : IAssetPackager
{
    /// <inheritdoc />
    public AssetContainer Package(BigInteger chainId, EthAddress contract, ProductId productId,
        ReadOnlyMemory<byte> zipPayload, ReadOnlyMemory<byte> contentKey) =>
        AssetContainer.EncryptCore(zipPayload.Span, contentKey.Span, chainId, contract, productId);
}

/// <summary>Authenticates asset containers and returns their ZIP payloads.</summary>
public sealed class AssetDecryptor : IAssetDecryptor
{
    /// <inheritdoc />
    public byte[] Decrypt(AssetContainer container, ReadOnlyMemory<byte> contentKey)
    {
        ArgumentNullException.ThrowIfNull(container);
        return container.DecryptCore(contentKey.Span);
    }
}

/// <summary>Wraps keys with ephemeral secp256k1 ECDH, HKDF-SHA256, and AES-GCM.</summary>
public sealed class EciesKeyWrapper : IContentKeyWrapper
{
    private readonly DelegateKeyStore? _delegateKeys;

    /// <summary>Creates a wrapper for storefront use.</summary>
    public EciesKeyWrapper() { }

    /// <summary>Creates a wrapper that can also unwrap using the Wallet delegate keystore.</summary>
    public EciesKeyWrapper(DelegateKeyStore delegateKeys) =>
        _delegateKeys = delegateKeys ?? throw new ArgumentNullException(nameof(delegateKeys));

    /// <inheritdoc />
    public WrappedContentKey Wrap(ReadOnlyMemory<byte> contentKey, ReadOnlyMemory<byte> delegatePublicKey) =>
        new(ContentKeys.Wrap(contentKey.Span, delegatePublicKey.Span));

    /// <inheritdoc />
    public byte[] Unwrap(WrappedContentKey wrappedKey)
    {
        ArgumentNullException.ThrowIfNull(wrappedKey);
        if (_delegateKeys is null)
            throw new InvalidOperationException("Unwrapping requires a delegate keystore.");

        return _delegateKeys.UnwrapContentKey(wrappedKey.Payload.Span);
    }
}
