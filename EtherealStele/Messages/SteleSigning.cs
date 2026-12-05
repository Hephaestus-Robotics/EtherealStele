using System;
using Nethereum.Signer;
using Nethereum.ABI.EIP712;
using Nethereum.ABI.FunctionEncoding.Attributes;

namespace EtherealStele
{
    /// <summary>
    /// The one place the EIP-712 domain is defined, plus thin sign/recover helpers
    /// over Nethereum's Eip712TypedDataSigner so callers don't repeat the setup.
    /// </summary>
    public static class SteleSigning
    {
        public const string DomainName = "EtherealStele";
        public const string DomainVersion = "1";
    }
}
