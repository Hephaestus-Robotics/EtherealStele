using System;
using System.Linq;
using System.Numerics;
using System.Text;
using Nethereum.Signer;
using Nethereum.Util;

namespace EtherealStele;

public static class SteleSigning
{
    public const string DomainName = "EtherealStele";
    public const string DomainVersion = "1";

    private static readonly Sha3Keccack Keccak =
        Sha3Keccack.Current;

    private static readonly byte[] DomainTypeHash =
        HashText(
            "EIP712Domain(string name,string version,uint256 chainId)");

    private static readonly byte[] NameHash =
        HashText(DomainName);

    private static readonly byte[] VersionHash =
        HashText(DomainVersion);

    public static Signed<T> Sign<T>(
        T message,
        BigInteger chainId,
        EthECKey key)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(message);
        ArgumentNullException.ThrowIfNull(key);

        byte[] hash = HashTypedData(message, chainId);

        var signature = key.SignAndCalculateV(hash);

        return new Signed<T>(
            message,
            EthECDSASignature.CreateStringSignature(signature)
        );
    }

    public static EthAddress RecoverSigner<T>(
        Signed<T> signed,
        BigInteger chainId)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(signed);

        try
        {
            byte[] hash = HashTypedData(
                signed.Message, chainId);

            var signature =
                EthECDSASignatureFactory
                    .ExtractECDSASignature(
                        signed.Signature);

            var key = EthECKey.RecoverFromSignature(
                signature, hash);

            if (key is null)
                throw new SignatureInvalidException(
                    "Could not recover the signer.");

            return new EthAddress(
                key.GetPublicAddress());
        }
        catch (SignatureInvalidException)
        {
            throw;
        }
        catch (Exception ex)
        {
            throw new SignatureInvalidException(
                "The EIP-712 signature is invalid.", ex);
        }
    }

    public static byte[] HashTypedData<T>(
        T message,
        BigInteger chainId)
        where T : class
    {
        ArgumentNullException.ThrowIfNull(message);

        if (chainId.Sign < 0)
            throw new ArgumentOutOfRangeException(
                nameof(chainId));

        byte[] domainSeparator = Hash(Join(
            DomainTypeHash,
            NameHash,
            VersionHash,
            Word(chainId)));

        byte[] structHash = message switch
        {
            Delegation m => HashDelegation(m),

            BindingBatch m => HashBindingBatch(m),

            BindingAttestation m =>
                HashBindingAttestation(m),

            DeviceChallenge m =>
                HashDeviceChallenge(m),

            _ => throw new NotSupportedException(
                $"Unsupported EIP-712 message: {typeof(T).Name}")
        };

        return Hash(Join(
            new byte[] { 0x19, 0x01 },
            domainSeparator,
            structHash));
    }

    private static byte[] HashDelegation(
        Delegation message)
    {
        return Hash(Join(
            HashText(
                "Delegation(address owner,address delegate,bytes delegatePublicKey,uint64 issuedAt,uint64 expiresAt)"),
            AddressWord(message.Owner),
            AddressWord(message.Delegate),
            Hash(message.DelegatePublicKey),
            Word(message.IssuedAt),
            Word(message.ExpiresAt)));
    }

    private static byte[] HashBindingBatch(
        BindingBatch message)
    {
        return Hash(Join(
            HashText(
                "BindingBatch(bytes32 root,uint32 leafCount,address device,uint64 issuedAt)"),
            FixedWord(message.Root, 32),
            Word(message.LeafCount),
            AddressWord(message.Device),
            Word(message.IssuedAt)));
    }

    private static byte[] HashBindingAttestation(
        BindingAttestation message)
    {
        return Hash(Join(
            HashText(
                "BindingAttestation(address contract,uint256 tokenId,address owner,address device,uint64 sequence,uint64 issuedAt,uint64 expiresAt)"),
            AddressWord(message.Contract),
            Word(message.TokenId),
            AddressWord(message.Owner),
            AddressWord(message.Device),
            Word(message.Sequence),
            Word(message.IssuedAt),
            Word(message.ExpiresAt)));
    }

    private static byte[] HashDeviceChallenge(
        DeviceChallenge message)
    {
        return Hash(Join(
            HashText(
                "DeviceChallenge(bytes32 nonce,address contract,uint256 tokenId,uint64 issuedAt,uint64 expiresAt)"),
            FixedWord(message.Nonce, 32),
            AddressWord(message.Contract),
            Word(message.TokenId),
            Word(message.IssuedAt),
            Word(message.ExpiresAt)));
    }

    private static byte[] HashText(string value)
    {
        return Hash(
            Encoding.UTF8.GetBytes(value));
    }

    private static byte[] Hash(byte[] value)
    {
        return Keccak.CalculateHash(value);
    }

    private static byte[] AddressWord(string value)
    {
        var address = new EthAddress(value);

        byte[] bytes = Convert.FromHexString(
            address.Value[2..]);

        var result = new byte[32];

        Buffer.BlockCopy(
            bytes, 0, result, 12, 20);

        return result;
    }

    private static byte[] FixedWord(
        byte[] value,
        int length)
    {
        if (value is null || value.Length != length)
            throw new FormatException(
                $"Expected exactly {length} bytes.");

        return value;
    }

    private static byte[] Word(BigInteger value)
    {
        if (value.Sign < 0 ||
            value >= (BigInteger.One << 256))
        {
            throw new ArgumentOutOfRangeException(
                nameof(value));
        }

        byte[] raw = value.ToByteArray(
            isUnsigned: true,
            isBigEndian: true);

        var result = new byte[32];

        Buffer.BlockCopy(
            raw, 0,
            result, 32 - raw.Length,
            raw.Length);

        return result;
    }

    private static byte[] Word(ulong value)
    {
        return Word(new BigInteger(value));
    }

    private static byte[] Word(uint value)
    {
        return Word(new BigInteger(value));
    }

    private static byte[] Join(params byte[][] values)
    {
        int length = values.Sum(v => v.Length);

        var result = new byte[length];

        int offset = 0;

        foreach (var value in values)
        {
            Buffer.BlockCopy(
                value, 0,
                result, offset,
                value.Length);

            offset += value.Length;
        }

        return result;
    }
}