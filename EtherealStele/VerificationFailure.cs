namespace EtherealStele;

public enum VerificationFailure
{
    None,
    AttestationExpired,
    AttestationSignatureInvalid,
    DelegationInvalid,
    DelegationExpired,
    BindingProofInvalid,
    NotOwner,
    DeviceMismatch,
    ChallengeFailed,
    WrongChain,
    ChainUnavailable,
}
