#nullable enable

using System;
using System.Globalization;
using System.IO;
using System.Numerics;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;
using System.Threading.Tasks;

namespace EtherealStele;

/// <summary>Public signed data needed by Checker for a software license.</summary>
public sealed record WalletLicenseProof(
    int Version, LicenseRef License, Signed<Delegation> Delegation,
    DeviceBinding Binding, Signed<BindingAttestation> Attestation, byte[]? WrappedKey = null)
{
    public const int CurrentVersion = 1;
    private const int MaxBytes = 256 * 1024;
    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new UInt256Converter() }
    };

    /// <summary>Writes the proof without any private key or password.</summary>
    public Task WriteAsync(Stream destination, CancellationToken cancellationToken = default) =>
        JsonSerializer.SerializeAsync(destination, this, Json, cancellationToken);

    /// <summary>Reads an untrusted proof. Its signatures must still be verified.</summary>
    public static async Task<WalletLicenseProof> ReadAsync(Stream source, CancellationToken cancellationToken = default)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        int count;
        while ((count = await source.ReadAsync(chunk, cancellationToken).ConfigureAwait(false)) != 0)
        {
            if (buffer.Length + count > MaxBytes)
                throw new FormatException("Wallet proof exceeds the supported size.");
            buffer.Write(chunk, 0, count);
        }

        buffer.Position = 0;
        var proof = await JsonSerializer.DeserializeAsync<WalletLicenseProof>(buffer, Json, cancellationToken)
            .ConfigureAwait(false);
        if (proof is not { Version: CurrentVersion, License: not null, Delegation.Message: not null,
            Binding.Leaf: not null, Attestation.Message: not null })
            throw new FormatException("This file is not a supported Wallet license proof.");

        return proof;
    }

    private sealed class UInt256Converter : JsonConverter<BigInteger>
    {
        public override BigInteger Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType != JsonTokenType.String ||
                !BigInteger.TryParse(reader.GetString(), NumberStyles.None, CultureInfo.InvariantCulture, out var value) ||
                value.Sign < 0 || value.GetBitLength() > 256)
                throw new JsonException("Expected a uint256 written as a decimal string.");
            return value;
        }

        public override void Write(Utf8JsonWriter writer, BigInteger value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value.ToString(CultureInfo.InvariantCulture));
    }
}
