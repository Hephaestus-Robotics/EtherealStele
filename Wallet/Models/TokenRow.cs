namespace Wallet.Models;

// Represents a license token displayed in the wallet interface.
public sealed record TokenRow(string CertificateId, string Contract, string TokenId, string Status);