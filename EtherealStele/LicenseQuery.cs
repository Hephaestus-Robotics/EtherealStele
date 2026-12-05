#nullable enable

using System;
using System.Threading;
using System.Threading.Tasks;

namespace EtherealStele;

// Provides read operations for retrieving license and product info.
public sealed class LicenseQuery : ILicenseQuery
{
    private readonly ILicenseContract _contract;

    // Used to retrieve on chain license and product data.
    public LicenseQuery(ILicenseContract contract)
    {
        _contract = contract ??
            throw new ArgumentNullException(nameof(contract));
    }

    // Initializes the query service with the contract used for data retrieval.
    public Task<LicenseInfo> GetLicenseAsync(
        LicenseRef license,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(license);

        return _contract.GetLicenseAsync(
            license,
            cancellationToken);
    }

    // Retrieves product info using contract adddress and product ID.
    public Task<ProductInfo> GetProductAsync(
        EthAddress contract,
        ProductId productId,
        CancellationToken cancellationToken = default)
    {
        return _contract.GetProductAsync(
            contract,
            productId,
            cancellationToken);
    }
}