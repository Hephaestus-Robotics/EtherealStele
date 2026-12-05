using System;
using System.Globalization;
using System.Numerics;
using System.Text;
using Nethereum.Util;

namespace EtherealStele;

// Provides functionality for creating, parsing, and validating license identifiers.
public static class LicenseIds
{
    // Prefix used to identify EtherealStele license identifiers.
    private const string Prefix = "ES";

    // Keccak-256 hashing implementation used to generate license checksums.
    private static readonly Sha3Keccack Keccak =
        Sha3Keccack.Current;

    // Creates a unique license identifer from a license reference.
    public static LicenseId Create(LicenseRef license)
    {
        ArgumentNullException.ThrowIfNull(license);

        if (license.ChainId.Sign < 0)
            throw new ArgumentOutOfRangeException(
                nameof(license.ChainId));

        if (license.TokenId.Sign < 0)
            throw new ArgumentOutOfRangeException(
                nameof(license.TokenId));

        var contract = new EthAddress(
            license.Contract).Value;

        // Builds a canonical representation of the licnese data for hashing.
        string canonical =
            $"{license.ChainId}:" +
            $"{contract.ToLowerInvariant()}:" +
            $"{license.TokenId}";

        // Bulds a Keccak-256 hash of the canonical license data.
        byte[] hash = Keccak.CalculateHash(
            Encoding.UTF8.GetBytes(canonical));

        // Uses the first 8 hexadecimal characters of the hash as a checksum.
        string checksum =
            Convert.ToHexString(hash)[..8];


        // Constructs the final license identifer using the prefix
        // chainID, contract address, tokenID, and checksum.
        string value =
            $"{Prefix}-" +
            $"{license.ChainId.ToString(CultureInfo.InvariantCulture)}-" +
            $"{contract[2..].ToUpperInvariant()}-" +
            $"{license.TokenId.ToString(CultureInfo.InvariantCulture)}-" +
            checksum;

        return new LicenseId(value);
    }

    // Parses a license idetnfier and reconstructs its corresponding license reference.
    public static LicenseRef Parse(LicenseId id)
    {
        if (string.IsNullOrWhiteSpace(id.Value))
            throw new FormatException(
                "License ID cannot be empty.");

        string[] parts = id.Value.Split('-');

        if (parts.Length != 5 ||
            parts[0] != Prefix ||
            parts[2].Length != 40 ||
            parts[4].Length != 8)
        {
            throw new FormatException(
                "Invalid License ID format.");
        }

        if (!BigInteger.TryParse(
                parts[1],
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var chainId) ||
            chainId.Sign < 0)
        {
            throw new FormatException(
                "Invalid chain ID.");
        }

        if (!BigInteger.TryParse(
                parts[3],
                NumberStyles.None,
                CultureInfo.InvariantCulture,
                out var tokenId) ||
            tokenId.Sign < 0)
        {
            throw new FormatException(
                "Invalid token ID.");
        }

        var contract = new EthAddress(
            "0x" + parts[2]);

        var license = new LicenseRef(
            chainId,
            contract.Value,
            tokenId);

        var expected = Create(license);

        if (!string.Equals(
                expected.Value,
                id.Value,
                StringComparison.OrdinalIgnoreCase))
        {
            throw new FormatException(
                "License ID checksum is invalid.");
        }

        return license;
    }

    // Checks whether a license identifier has a valid format and checksum.
    public static bool IsValid(LicenseId id)
    {
        try
        {
            Parse(id);
            return true;
        }
        catch (Exception ex) when (
            ex is FormatException ||
            ex is ArgumentException ||
            ex is OverflowException)
        {
            return false;
        }
    }
}