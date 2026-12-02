using Nethereum.Web3;

namespace EtherealStele;

public sealed class LicenseVerifier
{
    /// <param name="web3">Connected to the chain the licenses live on.</param>
    public LicenseVerifier(IWeb3 web3)
    {
        //
    }

    /// <summary>Creates a fresh, short-lived device challenge for a token.</summary>
    public DeviceChallenge CreateChallenge(LicenseRef license)
    {
        //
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
        //
    }
}
