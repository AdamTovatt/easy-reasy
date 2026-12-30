namespace EasyReasy.Auth
{
    /// <summary>
    /// The refresh token operations that creating a family and rotating it need: store, look up, consume, and invalidate
    /// a family. <see cref="IRefreshTokenStore"/> extends it with the subject-wide revocation a first-party session needs.
    /// </summary>
    public interface IRefreshTokenRotationStore
    {
        /// <summary>
        /// Stores a new refresh token.
        /// </summary>
        /// <param name="refreshToken">The refresh token to store.</param>
        /// <param name="cancellationToken">A token to cancel the operation.</param>
        Task StoreAsync(StoredRefreshToken refreshToken, CancellationToken cancellationToken = default);

        /// <summary>
        /// Retrieves a stored refresh token by its hash.
        /// </summary>
        /// <param name="tokenHash">The SHA-256 hash of the raw refresh token.</param>
        /// <param name="cancellationToken">A token to cancel the operation.</param>
        /// <returns>The stored refresh token, or null if not found.</returns>
        Task<StoredRefreshToken?> GetByTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default);

        /// <summary>
        /// Atomically marks a refresh token as consumed (used to obtain a new token pair).
        /// The implementation must ensure that only the first caller succeeds when concurrent
        /// requests attempt to consume the same token (e.g., using <c>UPDATE ... WHERE consumed_at IS NULL</c>
        /// and checking affected rows in SQL, or equivalent atomic operations in other stores).
        /// </summary>
        /// <param name="tokenHash">The SHA-256 hash of the consumed refresh token.</param>
        /// <param name="consumedAt">The UTC time when the token was consumed.</param>
        /// <param name="cancellationToken">A token to cancel the operation.</param>
        /// <returns>True if the token was successfully marked as consumed; false if it was already consumed by another request.</returns>
        Task<bool> MarkAsConsumedAsync(string tokenHash, DateTime consumedAt, CancellationToken cancellationToken = default);

        /// <summary>
        /// Marks every unconsumed token of a family as consumed, except the presented one and those issued in exchange
        /// for it (whose <see cref="StoredRefreshToken.ReplacesTokenHash"/> is <paramref name="presentedTokenHash"/>).
        /// Presenting a token proves its reply arrived, so the token it replaced and that token's other successors are
        /// finished.
        /// </summary>
        /// <remarks>
        /// <para>
        /// One atomic write, committed before this returns. A token already consumed keeps its time, so repeating the
        /// call changes nothing.
        /// </para>
        /// <para>
        /// In SQL the exclusion must be null-safe. A family's first token has a null link, and <c>&lt;&gt;</c> is never
        /// true of null, so with a plain <c>replaces_token_hash &lt;&gt; @presented</c> the first token would never be
        /// consumed and its reuse never detected:
        /// </para>
        /// <code>
        /// UPDATE refresh_tokens SET consumed_at = @consumedAt
        /// WHERE family_id = @familyId
        ///   AND consumed_at IS NULL
        ///   AND token_hash &lt;&gt; @presented
        ///   AND replaces_token_hash IS DISTINCT FROM @presented
        /// </code>
        /// </remarks>
        /// <param name="familyId">The family of the presented token.</param>
        /// <param name="presentedTokenHash">The SHA-256 hash of the presented refresh token.</param>
        /// <param name="consumedAt">The UTC time to mark the tokens consumed at.</param>
        /// <param name="cancellationToken">A token to cancel the operation.</param>
        Task ConsumeSupersededAsync(string familyId, string presentedTokenHash, DateTime consumedAt, CancellationToken cancellationToken = default);

        /// <summary>
        /// Invalidates all refresh tokens in a token family, consumed ones included.
        /// Called when token theft is detected (a consumed token is reused) or when a user logs out.
        /// </summary>
        /// <remarks>
        /// A refresh under way reads the token it consumed again after storing the next one, and gives the next one up
        /// if the consumed token is invalidated by then. So the consumed token must be marked too, and the write
        /// committed before this returns.
        /// </remarks>
        /// <param name="familyId">The family identifier of the token chain to invalidate.</param>
        /// <param name="cancellationToken">A token to cancel the operation.</param>
        Task InvalidateFamilyAsync(string familyId, CancellationToken cancellationToken = default);
    }
}
