using System;
using Nethereum.Signer;

namespace EtherealStele.Core;

public record Token(
    string SoftwareId,
    // This is who owns the license to the software
    string OwnerAddress,
    DateTimeOffset DateIssued,
    DateTimeOffset? DateExpired,
    // Unique Token Id, this will prevent duplicates
    string TokenId,
    // This is the issuer's signature 
    string Signature
);
public class TokenIssuer
{
    // Holds the issuer's private key
    private readonly EthECKey _issuerKey;
    // Issuer's public key
    public string IssuerAddress => _issuerKey.GetPublicAddress();

    // This creates the issuer from a hex private key string
    public TokenIssuer(string issuerPrivateKey) => _issuerKey = new EthECKey(issuerPrivateKey);

    // Creates and signs a new token for specific software and owner wallet
    // Expires is optional. If its null then the token/access never expires
    public Token Issue(string softwareId, string ownerAddress, DateTimeOffset? expires = null)
    {
        // Creates the Unique ID for this token, makes every token distinct
        // "N" is so that it doesn't include any -
        var tokenId = Guid.NewGuid().ToString("N");
        var issued = DateTimeOffset.UtcNow;
        // Creates the exact string that will be signed.
        var payload = Canonical(softwareId, ownerAddress, issued, expires, tokenId);
        // Signs the payload with the issuer's private key.
        var sig = new EthereumMessageSigner().EncodeUTF8AndSign(payload, _issuerKey);
        return new Token(softwareId, ownerAddress, issued, expires, tokenId, sig);
    }

    // Creates the exact string that gets signed. 
    // Token Issuer and Token Verifier use this so the payload is identical.
    // internal makes it so nothing outside of .Core can call it
    internal static string Canonical(string product, string owner, DateTimeOffset issued, DateTimeOffset? expires, string tokenId)
    {
        return $"Product: {product}, Owner: {owner.ToLowerInvariant()}, Issued: {issued.ToUnixTimeSeconds()}, Expires: {expires?.ToUnixTimeSeconds()}, TokenId: {tokenId}";
    }
}

// Makes sure that a token is valid for the software and not expired.
public class TokenVerifier
{
    // Public address of the issuer
    private readonly string _trustedIssuer;
    public TokenVerifier(string trustedIssuerAddress)
    {
        _trustedIssuer = trustedIssuerAddress;
    }

    // Returns true if all tests pass
    public bool Verify(Token token, string expected)
    {
        try
        {
            // If the token is for another product, or isn't valid
            // then we return false
            if (token.SoftwareId != expected)
            {
                return false;
            }

            // If an expiry date exists and is in the past, then return false
            // It should be noted { } is a pattern that checks if it has a value
            if (token.DateExpired is { } exp && exp < DateTimeOffset.UtcNow)
            {
                return false;
            }

            // Recreate the exact same payload that was signed at the time it was issued.
            var payload = TokenIssuer.Canonical(token.SoftwareId, token.OwnerAddress, token.DateIssued, token.DateExpired, token.TokenId);
            // Retrieve the address of the person who signed the payload
            var signer = new EthereumMessageSigner().EncodeUTF8AndEcRecover(payload, token.Signature);
            // It is only valid if the recovered address is the issuer we trust.
            return signer.Equals(_trustedIssuer, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            // Returns false in case of any errors.
            return false;
        }
    }
}