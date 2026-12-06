using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Numerics;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace EtherealStele;

/// <summary>Verifies ownership and device binding for a license.</summary>
public sealed class LicenseVerifier : ILicenseVerifier
{
    private const ulong ChallengeSeconds = 60;
    private readonly IChainClient _chain;
    private readonly ILicenseContract _contract;
    private readonly TimeProvider _timeProvider;
    private readonly DelegationService _delegations = new();
    private readonly DeviceBindingService _bindings = new();
    private readonly ConcurrentDictionary<LicenseRef, PendingChallenge> _pending = new();

    private sealed record PendingChallenge(string Nonce, ulong IssuedAt, ulong ExpiresAt);

    /// <summary>Creates a verifier using the license contract on the configured chain.</summary>
    public LicenseVerifier(IChainClient chain, ILicenseContract contract)
        : this(chain, contract, TimeProvider.System)
    {
    }

    /// <summary>Creates a verifier using the supplied clock for proof validity.</summary>
    public LicenseVerifier(IChainClient chain, ILicenseContract contract, TimeProvider timeProvider)
    {
        _chain = chain ?? throw new ArgumentNullException(nameof(chain));
        _contract = contract ?? throw new ArgumentNullException(nameof(contract));
        _timeProvider = timeProvider ?? throw new ArgumentNullException(nameof(timeProvider));
    }

    /// <summary>Creates a fresh, short-lived device challenge for a token.</summary>
    public DeviceChallenge CreateChallenge(LicenseRef license)
    {
        var key = Normalize(license);
        var issuedAt = checked((ulong)_timeProvider.GetUtcNow().ToUnixTimeSeconds());
        foreach (var entry in _pending)
        {
            if (entry.Value.ExpiresAt <= issuedAt)
                _pending.TryRemove(entry);
        }

        var nonce = RandomNumberGenerator.GetBytes(32);
        var challenge = new PendingChallenge(Convert.ToHexString(nonce), issuedAt, issuedAt + ChallengeSeconds);
        _pending[key] = challenge;
        return new DeviceChallenge
        {
            Nonce = nonce,
            Contract = key.Contract,
            TokenId = key.TokenId,
            IssuedAt = challenge.IssuedAt,
            ExpiresAt = challenge.ExpiresAt
        };
    }

    /// <summary>
    /// Runs the checks in order and stops at the first failure:
    /// chain ID, delegation, binding, attestation, device challenge, then on-chain ownerOf.
    /// If the chain can't be reached, a still-valid attestation stands in for ownerOf.
    /// </summary>
    public async Task<VerificationResult> VerifyAsync(
        LicenseRef license,
        Signed<Delegation> delegation,
        DeviceBinding binding,
        Signed<BindingAttestation> attestation,
        Signed<DeviceChallenge> challengeResponse,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        ArgumentNullException.ThrowIfNull(license);
        if (license.ChainId.Sign <= 0 || license.ChainId.GetBitLength() > 256)
            return new(VerificationFailure.WrongChain, false);

        LicenseRef key;
        try
        {
            key = Normalize(license);
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException)
        {
            return new(VerificationFailure.BindingProofInvalid, false);
        }

        var online = true;
        try
        {
            if (await _chain.GetChainIdAsync(cancellationToken).ConfigureAwait(false) != key.ChainId)
                return new(VerificationFailure.WrongChain, false);
        }
        catch (WrongChainException)
        {
            return new(VerificationFailure.WrongChain, false);
        }
        catch (ChainUnavailableException)
        {
            online = false;
        }

        var now = _timeProvider.GetUtcNow();
        var delegationFailure = _delegations.Verify(delegation, key.ChainId, now);
        if (delegationFailure != VerificationFailure.None)
            return new(delegationFailure, false);

        var owner = new EthAddress(delegation.Message.Owner);
        var delegateAddress = new EthAddress(delegation.Message.Delegate);
        if (binding?.Leaf is not { } leaf || !MatchesLicense(key, leaf.Contract, leaf.TokenId))
            return new(VerificationFailure.BindingProofInvalid, false);

        var bindingFailure = _bindings.Verify(binding, key.ChainId, owner.Value);
        if (bindingFailure != VerificationFailure.None)
            return new(bindingFailure, false);

        var device = new EthAddress(leaf.Device);
        var seconds = (ulong)now.ToUnixTimeSeconds();
        if (attestation?.Message is not { } proof ||
            !MatchesLicense(key, proof.Contract, proof.TokenId) ||
            !MatchesAddress(proof.Owner, owner.Value) || !MatchesAddress(proof.Device, device.Value) ||
            proof.Sequence != leaf.Sequence ||
            proof.IssuedAt < delegation.Message.IssuedAt || proof.IssuedAt < binding.Batch.Message.IssuedAt ||
            proof.IssuedAt > seconds || proof.ExpiresAt <= proof.IssuedAt ||
            proof.ExpiresAt - proof.IssuedAt > (ulong)AttestationIssuer.DefaultLifetime.TotalSeconds ||
            !SignedBy(attestation, key.ChainId, delegateAddress))
        {
            return new(VerificationFailure.AttestationSignatureInvalid, false);
        }

        if (proof.ExpiresAt <= seconds)
            return new(VerificationFailure.AttestationExpired, false);

        if (!VerifyChallenge(key, challengeResponse, device, seconds))
            return new(VerificationFailure.ChallengeFailed, false);

        cancellationToken.ThrowIfCancellationRequested();
        if (!online)
            return new(VerificationFailure.None, false);

        try
        {
            var currentOwner = await _contract.GetOwnerAsync(key, cancellationToken).ConfigureAwait(false);
            return new(currentOwner == owner ? VerificationFailure.None : VerificationFailure.NotOwner, true);
        }
        catch (WrongChainException)
        {
            return new(VerificationFailure.WrongChain, false);
        }
        catch (ChainUnavailableException)
        {
            cancellationToken.ThrowIfCancellationRequested();
            return new(VerificationFailure.None, false);
        }
        catch (TransactionRevertedException)
        {
            return new(VerificationFailure.NotOwner, true);
        }
    }

    private bool VerifyChallenge(LicenseRef license, Signed<DeviceChallenge> response, EthAddress device, ulong now)
    {
        if (response?.Message is not { } challenge || challenge.Nonce is not { Length: 32 } ||
            !_pending.TryGetValue(license, out var expected) || expected.ExpiresAt <= now ||
            expected.IssuedAt > now || challenge.IssuedAt != expected.IssuedAt ||
            challenge.ExpiresAt != expected.ExpiresAt || Convert.ToHexString(challenge.Nonce) != expected.Nonce ||
            !MatchesLicense(license, challenge.Contract, challenge.TokenId) ||
            !SignedBy(response, license.ChainId, device))
        {
            return false;
        }

        return _pending.TryRemove(new KeyValuePair<LicenseRef, PendingChallenge>(license, expected));
    }

    private static bool MatchesLicense(LicenseRef license, string contract, BigInteger tokenId) =>
        tokenId == license.TokenId && MatchesAddress(contract, license.Contract);

    private static bool MatchesAddress(string value, string normalized)
    {
        try
        {
            return new EthAddress(value).Value == normalized;
        }
        catch (Exception ex) when (ex is ArgumentException or FormatException)
        {
            return false;
        }
    }

    private static bool SignedBy<T>(Signed<T> signed, BigInteger chain, EthAddress signer) where T : class
    {
        try
        {
            return SteleSigning.RecoverSigner(signed, chain) == signer;
        }
        catch (SignatureInvalidException)
        {
            return false;
        }
    }

    private static LicenseRef Normalize(LicenseRef license)
    {
        ArgumentNullException.ThrowIfNull(license);
        if (license.ChainId.Sign <= 0 || license.ChainId.GetBitLength() > 256 ||
            license.TokenId.Sign < 0 || license.TokenId.GetBitLength() > 256)
        {
            throw new ArgumentOutOfRangeException(nameof(license));
        }

        return license with { Contract = new EthAddress(license.Contract).Value };
    }
}
