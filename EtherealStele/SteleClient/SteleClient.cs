#nullable enable

using System;

namespace EtherealStele;

// Provides a single entry point for accessing EtherealStele services.
public sealed class SteleClient
{
    private SteleClient(
        IChainClient chain,
        ILicenseContract contract)
    {
        Chain = chain;
        Contract = contract;

        Issuer = new LicenseIssuer(contract);
        Query = new LicenseQuery(contract);
        Verifier = new LicenseVerifier(chain, contract);

        Delegations = new DelegationService();

        Bindings = new DeviceBindingService();

        Attestations = new AttestationIssuer();

        CertificateRenderer = new SvgCertificateRenderer();

        ContentKeyWrapper = new EciesKeyWrapper();

        AssetPackager = new AssetPackager();

        AssetDecryptor = new AssetDecryptor();
    }

    // Gets the configured blockchain connection.
    public IChainClient Chain { get; }

    // Gets the license contract service.
    public ILicenseContract Contract { get; }

    // Gets the license issuing service.
    public ILicenseIssuer Issuer { get; }

    // Gets the license query service.
    public ILicenseQuery Query { get; }

    // Gets the license verification service.
    public ILicenseVerifier Verifier { get; }

    // Gets the delegation service.
    public IDelegationService Delegations { get; }

    // Gets the device binding service.
    public IDeviceBindingService Bindings { get; }

    // Gets the attestation issuing service.
    public IAttestationIssuer Attestations { get; }

    // Gets the SVG certificate rendering service.
    public ICertificateRenderer CertificateRenderer { get; }

    // Gets the content key wrapping service.
    public IContentKeyWrapper ContentKeyWrapper { get; }

    // Gets the encrypted asset packaging service.
    public IAssetPackager AssetPackager { get; }

    // Gets the encrypted asset decryption service.
    public IAssetDecryptor AssetDecryptor { get; }

    // Creates an EtherealStele client using the supplied configuration.
    public static SteleClient Create(SteleOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);

        ArgumentException.ThrowIfNullOrWhiteSpace(options.RpcUrl);

        if (options.ChainId.Sign <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(options),
                "The chain ID must be positive.");
        }

        var chain = new ChainClient(
            options.RpcUrl,
            options.ChainId,
            options.Sender);

        var contract = new LicenseContract(chain);

        return new SteleClient(chain, contract);
    }
}