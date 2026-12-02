using System;

namespace EtherealStele;

/// <summary>
/// Issues attestations signed by key D.
/// </summary>
public class Attestations
{
    /// <summary>Default lifetime, which is also the offline grace period.</summary>
    public static readonly TimeSpan DefaultLifetime = TimeSpan.FromHours(24);

    /// <summary>Signs an attestation for <paramref name="binding"/> valid for <paramref name="lifetime"/>.</summary>
    public static Signed<BindingAttestation> Issue(
        DeviceBinding binding, string owner, ISteleSigner keyD, TimeSpan lifetime)
    {
        throw new NotImplementedException();
    }
}
