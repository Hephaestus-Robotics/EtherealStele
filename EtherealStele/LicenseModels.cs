using System;
using System.Numerics;

namespace EtherealStele;

/// <summary>An Ethereum address normalized to lowercase hexadecimal.</summary>
public readonly record struct EthAddress
{
    /// <summary>Creates an address from 20 hexadecimal bytes, with an optional 0x prefix.</summary>
    public EthAddress(string value) => Value = FixedHex.Normalize(value, 20);

    /// <summary>The normalized address with a 0x prefix.</summary>
    public string Value { get; }

    /// <inheritdoc />
    public override string ToString() => Value ?? string.Empty;
}

/// <summary>A 32-byte hash normalized to lowercase hexadecimal.</summary>
public readonly record struct Hash32
{
    /// <summary>Creates a hash from 32 hexadecimal bytes, with an optional 0x prefix.</summary>
    public Hash32(string value) => Value = FixedHex.Normalize(value, 32);

    /// <summary>The normalized hash with a 0x prefix.</summary>
    public string Value { get; }

    /// <inheritdoc />
    public override string ToString() => Value ?? string.Empty;
}

internal static class FixedHex
{
    internal static string Normalize(string value, int byteCount)
    {
        ArgumentNullException.ThrowIfNull(value);
        var hex = value.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? value[2..] : value;
        if (hex.Length != byteCount * 2)
            throw new FormatException($"Expected exactly {byteCount} hexadecimal bytes.");

        return "0x" + Convert.ToHexStringLower(Convert.FromHexString(hex));
    }
}

/// <summary>Identifies a product within a license contract.</summary>
public readonly record struct ProductId
{
    /// <summary>Creates a product identifier from an unsigned 256-bit integer.</summary>
    public ProductId(BigInteger value)
    {
        if (value.Sign < 0 || value >= (BigInteger.One << 256))
            throw new ArgumentOutOfRangeException(nameof(value));

        Value = value;
    }

    /// <summary>The on-chain identifier.</summary>
    public BigInteger Value { get; }
}

/// <summary>The human-readable identifier printed on a license certificate.</summary>
public readonly record struct LicenseId(string Value);

/// <summary>Describes a registered product and its optional asset key commitment.</summary>
public sealed record ProductInfo(ProductId Id, ProductKind Kind, Hash32? ContentKeyHash);

/// <summary>Describes a minted token, its product, current owner, and metadata URI.</summary>
public sealed record LicenseInfo(LicenseRef License, ProductId ProductId, EthAddress Owner, string TokenUri);

/// <summary>Requests that one license be minted to a recipient.</summary>
public sealed record MintRequest(ProductId ProductId, EthAddress Recipient);

/// <summary>Identifies the minted license and its confirmed transaction.</summary>
public sealed record MintResult(LicenseRef License, Hash32 TransactionHash);

/// <summary>The signed reply to a fresh device challenge.</summary>
public sealed record DeviceChallengeResponse(Signed<DeviceChallenge> Challenge);
