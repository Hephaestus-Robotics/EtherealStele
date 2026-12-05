using System;

namespace EtherealStele;

/// <summary>The developer-supplied SVG used to render certificates.</summary>
public sealed record CertificateTemplate(string Svg);

/// <summary>The license data to include on a certificate.</summary>
public sealed record CertificateData(LicenseId Id, LicenseInfo License, ProductInfo Product);

/// <summary>A content key encrypted for the delegate's public key.</summary>
public sealed record WrappedContentKey(ReadOnlyMemory<byte> Payload);
