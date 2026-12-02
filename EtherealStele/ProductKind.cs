namespace EtherealStele
{
    /// <summary>
    /// What a license contract's tokens unlock.
    /// </summary>
    public enum ProductKind : byte
    {
        /// <summary>The program checks for the token before running.  No encryption.</summary>
        License = 0,
        
        /// <summary>The token unlocks an encrypted content bundle.</summary>
        Asset = 1,
    }
}
