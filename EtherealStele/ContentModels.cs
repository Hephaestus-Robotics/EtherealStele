using System;

namespace EtherealStele;

/// <summary>The developer-supplied SVG used to render certificates.</summary>
public sealed record CertificateTemplate(string Svg);

/// <summary>The license data to include on a certificate.</summary>
public sealed record CertificateData(LicenseId Id, LicenseInfo License, ProductInfo Product);

/// <summary>Identifies an encrypted container's format, product, and encryption nonce.</summary>
public sealed record AssetContainerHeader(int Version, ProductId ProductId, ReadOnlyMemory<byte> Nonce);

/// <summary>An encrypted payload and its authentication tag.</summary>
public sealed record AssetContainer(
    AssetContainerHeader Header, ReadOnlyMemory<byte> Ciphertext, ReadOnlyMemory<byte> Tag);

/// <summary>A content key encrypted for the delegate's public key.</summary>
public sealed record WrappedContentKey(ReadOnlyMemory<byte> Payload);
