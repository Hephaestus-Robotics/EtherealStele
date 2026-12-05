#nullable enable

using System;

namespace EtherealStele;

/// <summary>Base class for failures reported by EtherealStele services.</summary>
public class SteleException(string message, Exception? innerException = null) : Exception(message, innerException)
{
}

/// <summary>The configured Ethereum endpoint could not be reached.</summary>
public sealed class ChainUnavailableException(string message, Exception? innerException = null)
    : SteleException(message, innerException)
{
}

/// <summary>A signed message could not be authenticated.</summary>
public sealed class SignatureInvalidException(string message, Exception? innerException = null)
    : SteleException(message, innerException)
{
}

/// <summary>An encrypted asset container could not be decrypted or authenticated.</summary>
public sealed class AssetDecryptionException(string message, Exception? innerException = null)
    : SteleException(message, innerException)
{
}


/// <summary>The endpoint is on a different chain than the one the caller expects.</summary>
public sealed class WrongChainException(string message, Exception? innerException = null)
    : SteleException(message, innerException)
{
}

/// <summary>The contract rejected a call or a mined transaction reverted.</summary>
public sealed class TransactionRevertedException(string message, Exception? innerException = null)
    : SteleException(message, innerException)
{
}
