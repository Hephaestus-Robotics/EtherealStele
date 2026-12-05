using System;
using System.Numerics;
using Nethereum.Signer;

namespace EtherealStele;

/// <summary>Creates and verifies EIP-712 delegations from an owner to key D.</summary>
public sealed class DelegationService : IDelegationService
{
    /// <inheritdoc />
    public Delegation Create(EthAddress owner, EthAddress delegateAddress, ReadOnlyMemory<byte> delegatePublicKey,
        DateTimeOffset issuedAt, DateTimeOffset expiresAt)
    {
        var issued = issuedAt.ToUnixTimeSeconds();
        var expires = expiresAt.ToUnixTimeSeconds();
        if (issued < 0 || expires <= issued)
            throw new ArgumentOutOfRangeException(nameof(expiresAt), "Expiry must follow issuance in Unix seconds.");

        var delegation = new Delegation
        {
            Owner = owner.ToString(),
            Delegate = delegateAddress.ToString(),
            DelegatePublicKey = delegatePublicKey.ToArray(),
            IssuedAt = (ulong)issued,
            ExpiresAt = (ulong)expires
        };
        Validate(delegation);
        return delegation;
    }

    /// <inheritdoc />
    public Signed<Delegation> Sign(Delegation delegation, BigInteger chainId, IOwnerSigner owner)
    {
        ArgumentNullException.ThrowIfNull(delegation);
        ArgumentNullException.ThrowIfNull(owner);
        if (chainId <= 0 || chainId >= (BigInteger.One << 256))
            throw new ArgumentOutOfRangeException(nameof(chainId));
        if (Validate(delegation) != owner.Address)
            throw new ArgumentException("The signer must match the delegation owner.", nameof(owner));

        return owner.Sign(delegation, chainId);
    }

    /// <inheritdoc />
    public VerificationFailure Verify(Signed<Delegation> delegation, BigInteger chainId, DateTimeOffset now)
    {
        if (delegation?.Message is not { } message || chainId <= 0 || chainId >= (BigInteger.One << 256))
            return VerificationFailure.DelegationInvalid;

        try
        {
            var owner = Validate(message);
            var currentTime = now.ToUnixTimeSeconds();
            if (currentTime < 0 || message.IssuedAt > (ulong)currentTime ||
                SteleSigning.RecoverSigner(delegation, chainId) != owner)
            {
                return VerificationFailure.DelegationInvalid;
            }

            return message.ExpiresAt <= (ulong)currentTime
                ? VerificationFailure.DelegationExpired
                : VerificationFailure.None;
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException or SignatureInvalidException)
        {
            return VerificationFailure.DelegationInvalid;
        }
    }

    private static EthAddress Validate(Delegation delegation)
    {
        if (delegation.ExpiresAt <= delegation.IssuedAt)
            throw new ArgumentException("Delegation expiry must follow issuance.", nameof(delegation));

        var owner = new EthAddress(delegation.Owner);
        var delegateAddress = new EthAddress(delegation.Delegate);
        if (delegation.DelegatePublicKey is not { Length: 65 } key || key[0] != 4)
            throw new ArgumentException("The delegate must supply an uncompressed public key.", nameof(delegation));

        var derivedAddress = new EthAddress(new EthECKey(key, false).GetPublicAddress());
        if (derivedAddress != delegateAddress)
            throw new ArgumentException("The public key does not match the delegate address.", nameof(delegation));

        return owner;
    }
}
