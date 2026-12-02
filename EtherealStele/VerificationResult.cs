namespace EtherealStele;

public record VerificationResult(VerificationFailure Failure, bool CheckedOnChain)
{
    public bool IsValid => Failure == VerificationFailure.None;
}
