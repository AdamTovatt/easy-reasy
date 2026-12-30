namespace EasyReasy.Auth
{
    /// <summary>
    /// A refresh token issued to an OAuth client. It works as <see cref="StoredRefreshToken"/> does for a first-party
    /// session (rotation within a family, reuse invalidating the family) and adds the client it is bound to and the
    /// grant it was issued under. It is kept in <see cref="IOAuthServerStore"/>, apart from
    /// <see cref="IRefreshTokenStore"/>, so a first-party session policy such as
    /// <see cref="ConcurrentSessionPolicy.SingleSession"/> never reaches a client's connection and a client's refresh
    /// token is never redeemable at the first-party refresh endpoint.
    /// </summary>
    public sealed class OAuthRefreshToken
    {
        /// <summary>
        /// The SHA-256 hash (lowercase hex) of the raw refresh token. The primary lookup key.
        /// </summary>
        public required string TokenHash { get; init; }

        /// <summary>
        /// The family the token belongs to. Every token rotated from one authorization code shares it, and a token
        /// presented after it was consumed invalidates the whole family.
        /// </summary>
        public required string FamilyId { get; init; }

        /// <summary>
        /// The <see cref="TokenHash"/> of the token this one was issued in exchange for, or null for a family's first
        /// token and for a row stored before the store kept this link. The row it names may already have been deleted.
        /// </summary>
        public required string? ReplacesTokenHash { get; init; }

        /// <summary>
        /// The application's id for the grant the token was issued under (<see cref="OAuthGrant.GrantId"/>). Revoking
        /// the grant invalidates every family under it.
        /// </summary>
        public required string GrantId { get; init; }

        /// <summary>
        /// The client the token is bound to. Only that client can refresh or revoke it.
        /// </summary>
        public required string ClientId { get; init; }

        /// <summary>
        /// The subject the token's access tokens are issued for.
        /// </summary>
        public required string Subject { get; init; }

        /// <summary>
        /// The authentication type the token's access tokens carry.
        /// </summary>
        public required string AuthType { get; init; }

        /// <summary>
        /// The claims the next access token is built from, serialized with <see cref="RefreshTokenClaims.SerializeClaims"/>,
        /// or null for none.
        /// </summary>
        public string? SerializedClaims { get; init; }

        /// <summary>
        /// The roles the next access token carries, serialized with <see cref="RefreshTokenClaims.SerializeRoles"/>, or
        /// null for none.
        /// </summary>
        public string? SerializedRoles { get; init; }

        /// <summary>
        /// The UTC time the token was issued.
        /// </summary>
        public required DateTime CreatedAt { get; init; }

        /// <summary>
        /// The UTC time the token expires.
        /// </summary>
        public required DateTime ExpiresAt { get; init; }

        /// <summary>
        /// The UTC time the token was superseded for good: a token issued in exchange for it, or for the same token as
        /// it, was presented. Null until then, also after it has been used itself, since the reply to that refresh may
        /// have been lost.
        /// </summary>
        public DateTime? ConsumedAt { get; set; }

        /// <summary>
        /// Whether the token's family or grant has been invalidated.
        /// </summary>
        public bool IsInvalidated { get; set; }

        /// <summary>
        /// Binds a refresh token to the client and grant it is issued to. Every other value is kept.
        /// </summary>
        /// <param name="token">The token.</param>
        /// <param name="clientId">The client to bind it to.</param>
        /// <param name="grantId">The grant it is issued under.</param>
        /// <returns>The client's refresh token.</returns>
        public static OAuthRefreshToken FromStoredRefreshToken(StoredRefreshToken token, string clientId, string grantId)
        {
            ArgumentNullException.ThrowIfNull(token);
            ArgumentNullException.ThrowIfNull(clientId);
            ArgumentNullException.ThrowIfNull(grantId);

            return new OAuthRefreshToken
            {
                TokenHash = token.TokenHash,
                FamilyId = token.FamilyId,
                ReplacesTokenHash = token.ReplacesTokenHash,
                GrantId = grantId,
                ClientId = clientId,
                Subject = token.Subject,
                AuthType = token.AuthType,
                SerializedClaims = token.SerializedClaims,
                SerializedRoles = token.SerializedRoles,
                CreatedAt = token.CreatedAt,
                ExpiresAt = token.ExpiresAt,
                ConsumedAt = token.ConsumedAt,
                IsInvalidated = token.IsInvalidated,
            };
        }

        /// <summary>
        /// This token without its client and grant, which <see cref="StoredRefreshToken"/> has no place for. Check that
        /// they are the expected ones first.
        /// </summary>
        /// <returns>The token as a <see cref="StoredRefreshToken"/>.</returns>
        public StoredRefreshToken ToStoredRefreshToken()
        {
            return new StoredRefreshToken
            {
                TokenHash = TokenHash,
                Subject = Subject,
                AuthType = AuthType,
                FamilyId = FamilyId,
                ReplacesTokenHash = ReplacesTokenHash,
                CreatedAt = CreatedAt,
                ExpiresAt = ExpiresAt,
                ConsumedAt = ConsumedAt,
                IsInvalidated = IsInvalidated,
                SerializedClaims = SerializedClaims,
                SerializedRoles = SerializedRoles,
            };
        }
    }
}
