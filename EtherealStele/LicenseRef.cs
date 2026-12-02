using System.Numerics;
using System.Runtime.CompilerServices;

namespace EtherealStele
{
    public record LicenseRef(BigInteger ChainId, string Contract, BigInteger TokenId);
}
