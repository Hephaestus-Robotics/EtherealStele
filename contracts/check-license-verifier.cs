#:project ../EtherealStele/EtherealStele.csproj
#:property PublishAot=false
using System.Numerics;
using EtherealStele;
using Nethereum.Signer;

var owner = new Signer();
var device = new Signer();
var chain = new Chain { Owner = owner.Address };
var clock = new Clock();
var verifier = new LicenseVerifier(chain, chain, clock);
var license = new LicenseRef(31337, "0x" + new string('1', 40), 1);
var delegationService = new DelegationService();
var delegation = delegationService.Sign(delegationService.Create(owner.Address, device.Address, device.PublicKey,
    clock.Now.AddMinutes(-1), clock.Now.AddDays(2)), license.ChainId, owner);
var binding = new DeviceBindingService().Bind([new BindingLeaf
{
    ChainId = license.ChainId, Contract = license.Contract, TokenId = license.TokenId,
    Device = device.Address.Value, Sequence = 1
}], license.ChainId, owner).Single();
var issuer = new AttestationIssuer(timeProvider: clock);
var attestation = issuer.Issue(binding, owner.Address.Value, device);
var challenge = device.Sign(verifier.CreateChallenge(license), license.ChainId);
await Check(challenge, VerificationFailure.None, true);
await Check(challenge, VerificationFailure.ChallengeFailed, false);
var unsolicited = device.Sign(new DeviceChallenge
{
    Nonce = new byte[32], Contract = license.Contract, TokenId = 1,
    IssuedAt = challenge.Message.IssuedAt, ExpiresAt = challenge.Message.ExpiresAt
}, license.ChainId);
await Check(unsolicited, VerificationFailure.ChallengeFailed, false);
chain.Owner = device.Address;
await Check(Fresh(), VerificationFailure.NotOwner, true);
chain.Offline = true;
await Check(Fresh(), VerificationFailure.None, false);
clock.Now += TimeSpan.FromDays(1);
await Check(Fresh(), VerificationFailure.AttestationExpired, false);
Console.WriteLine("License verifier smoke check passed.");

Signed<DeviceChallenge> Fresh() => device.Sign(verifier.CreateChallenge(license), license.ChainId);

async Task Check(Signed<DeviceChallenge> response, VerificationFailure failure, bool onChain)
{
    var result = await verifier.VerifyAsync(license, delegation, binding, attestation, response);
    if (result != new VerificationResult(failure, onChain))
        throw new InvalidOperationException($"Expected {failure} / {onChain}, got {result}.");
}

sealed class Clock : TimeProvider
{
    public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow.AddSeconds(5);
    public override DateTimeOffset GetUtcNow() => Now;
}

sealed class Signer : IOwnerSigner
{
    private readonly EthECKey _key = EthECKey.GenerateKey();
    public byte[] PublicKey => _key.GetPubKey();
    public EthAddress Address => new(_key.GetPublicAddress());
    public Signed<T> Sign<T>(T message, BigInteger chainId) where T : class => SteleSigning.Sign(message, chainId, _key);
}

sealed class Chain : IChainClient, ILicenseContract
{
    public EthAddress Owner { get; set; }
    public bool Offline { get; set; }
    public Task<BigInteger> GetChainIdAsync(CancellationToken ct = default) =>
        Offline ? throw new ChainUnavailableException("offline") : Task.FromResult(new BigInteger(31337));
    public Task<EthAddress> GetOwnerAsync(LicenseRef license, CancellationToken ct = default) => Task.FromResult(Owner);
    public Task<Hash32> RegisterProductAsync(EthAddress contract, ProductInfo product, CancellationToken ct = default) =>
        throw new NotSupportedException();
    public Task<ProductInfo> GetProductAsync(EthAddress contract, ProductId product, CancellationToken ct = default) =>
        throw new NotSupportedException();
    public Task<LicenseInfo> GetLicenseAsync(LicenseRef license, CancellationToken ct = default) =>
        throw new NotSupportedException();
    public Task<MintResult> MintAsync(EthAddress contract, MintRequest request, CancellationToken ct = default) =>
        throw new NotSupportedException();
}
