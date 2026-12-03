using System;
using System.Threading;
using System.Threading.Tasks;

namespace EtherealStele;

/// <summary>Verifies ownership and device binding for a license.</summary>
public sealed class LicenseVerifier : ILicenseVerifier
{
    /// <summary>Creates a verifier using the license contract on the configured chain.</summary>
    public LicenseVerifier(IChainClient chain, ILicenseContract contract)
    {
        ArgumentNullException.ThrowIfNull(chain);
        ArgumentNullException.ThrowIfNull(contract);
    }

    /// <summary>Creates a fresh, short-lived device challenge for a token.</summary>
    public DeviceChallenge CreateChallenge(LicenseRef license)
    {
        throw new NotImplementedException();
    }

    /// <summary>
    /// Runs the checks in order and stops at the first failure:
    /// chain ID, delegation, binding, attestation, device challenge, then on-chain ownerOf.
    /// If the chain can't be reached, a still-valid attestation stands in for ownerOf.
    /// </summary>
    public Task<VerificationResult> VerifyAsync(
        LicenseRef license,
        Signed<Delegation> delegation,
        DeviceBinding binding,
        Signed<BindingAttestation> attestation,
        Signed<DeviceChallenge> challengeResponse,
        CancellationToken cancellationToken = default)
    {
        throw new NotImplementedException();
    }
}
