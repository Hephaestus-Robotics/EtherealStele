#nullable enable

using System;
using System.Threading;
using System.Threading.Tasks;

namespace EtherealStele;

// Allows us to issue new licenses through a license contract.
public sealed class LicenseIssuer : ILicenseIssuer
{
    private readonly ILicenseContract _contract;

    // Initializes the issuer with the contract used to mint licenses
    public LicenseIssuer(ILicenseContract contract)
    {
        _contract = contract ??
            throw new ArgumentNullException(nameof(contract));
    }

    // Mints a new license.
    public Task<MintResult> MintAsync(
        EthAddress contract,
        MintRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        return _contract.MintAsync(
            contract,
            request,
            cancellationToken);
    }
}