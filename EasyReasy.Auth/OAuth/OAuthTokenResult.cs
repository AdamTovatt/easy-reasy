using System.Diagnostics.CodeAnalysis;

namespace EasyReasy.Auth
{
    /// <summary>
    /// The outcome of a token request, reported to <see cref="IAuthAuditLogger.OnOAuthTokenAsync"/>. It never carries a
    /// code or token. Use the static factory methods <see cref="Succeeded"/> and <see cref="Failed"/> to create instances.
    /// </summary>
    public sealed class OAuthTokenResult
    {
        private OAuthTokenResult(
            OAuthGrantType? grantType,
            string? clientId,
            string? grantId,
            string? subject,
            string? familyId,
            OAuthTokenFailureReason? failureReason,
            RefreshRefusal? refusal)
        {
            GrantType = grantType;
            ClientId = clientId;
            GrantId = grantId;
            Subject = subject;
            FamilyId = familyId;
            FailureReason = failureReason;
            Refusal = refusal;
        }

        /// <summary>
        /// Whether tokens were issued.
        /// </summary>
        [MemberNotNullWhen(true, nameof(GrantType), nameof(ClientId), nameof(GrantId))]
        [MemberNotNullWhen(false, nameof(FailureReason))]
        public bool Success => FailureReason == null;

        /// <summary>
        /// The grant type, or null when the request named none the server supports.
        /// </summary>
        public OAuthGrantType? GrantType { get; }

        /// <summary>
        /// The client id the request named, authenticated or not; null when it named none. Check
        /// <see cref="FailureReason"/> before trusting it: on <see cref="OAuthTokenFailureReason.InvalidClient"/> it is
        /// only what the caller claimed.
        /// </summary>
        public string? ClientId { get; }

        /// <summary>
        /// The grant the code or refresh token belongs to, when one was found.
        /// </summary>
        public string? GrantId { get; }

        /// <summary>
        /// The subject the tokens are for, when a code or refresh token was found.
        /// </summary>
        public string? Subject { get; }

        /// <summary>
        /// The refresh token family, when a code or refresh token was found.
        /// </summary>
        public string? FamilyId { get; }

        /// <summary>
        /// Why the request was refused, or null on success.
        /// </summary>
        public OAuthTokenFailureReason? FailureReason { get; }

        /// <summary>
        /// Why the <see cref="IOAuthGrantHandler"/> denied a refresh, when it said so with
        /// <see cref="RefreshClaimsDecision.Deny(string)"/>; the <see cref="FailureReason"/> is then
        /// <see cref="OAuthTokenFailureReason.DeniedByHandler"/>. <c>null</c> on success and on every other failure. It
        /// is for the audit record only: the client is answered in RFC 6749's error format, without it.
        /// </summary>
        public RefreshRefusal? Refusal { get; }

        /// <summary>
        /// Creates the result of a request that issued tokens.
        /// </summary>
        /// <param name="grantType">The grant type.</param>
        /// <param name="clientId">The authenticated client.</param>
        /// <param name="grantId">The grant the tokens were issued under.</param>
        /// <param name="subject">The subject the tokens are for.</param>
        /// <param name="familyId">The refresh token family.</param>
        /// <returns>A successful result.</returns>
        public static OAuthTokenResult Succeeded(OAuthGrantType grantType, string clientId, string grantId, string? subject, string? familyId)
        {
            return new OAuthTokenResult(grantType, clientId, grantId, subject, familyId, null, refusal: null);
        }

        /// <summary>
        /// Creates the result of a refused request.
        /// </summary>
        /// <param name="reason">Why it was refused.</param>
        /// <param name="grantType">The grant type, or null when the request named none the server supports.</param>
        /// <param name="clientId">The client id the request named, or null when it named none.</param>
        /// <param name="grantId">The grant the code or refresh token belongs to, when one was found.</param>
        /// <param name="subject">The subject, when a code or refresh token was found.</param>
        /// <param name="familyId">The refresh token family, when a code or refresh token was found.</param>
        /// <returns>A failed result.</returns>
        public static OAuthTokenResult Failed(
            OAuthTokenFailureReason reason,
            OAuthGrantType? grantType,
            string? clientId,
            string? grantId = null,
            string? subject = null,
            string? familyId = null)
        {
            return new OAuthTokenResult(grantType, clientId, grantId, subject, familyId, reason, refusal: null);
        }

        /// <summary>
        /// Creates the result of a refresh the rotation refused, with its failure as the token endpoint reports it and
        /// the handler's <see cref="RefreshResult.Refusal"/>, which only a denial carries.
        /// </summary>
        /// <param name="refused">The refused refresh.</param>
        /// <param name="clientId">The authenticated client.</param>
        /// <param name="grantId">The grant the refresh token belongs to.</param>
        /// <returns>A failed result.</returns>
        internal static OAuthTokenResult RefreshRefused(RefreshResult refused, string clientId, string grantId)
        {
            if (refused.Success)
            {
                throw new ArgumentException("A successful refresh was not refused.", nameof(refused));
            }

            return new OAuthTokenResult(
                OAuthGrantType.RefreshToken,
                clientId,
                grantId,
                refused.Subject,
                refused.FamilyId,
                ToTokenFailureReason(refused.FailureReason.Value),
                refused.Refusal);
        }

        private static OAuthTokenFailureReason ToTokenFailureReason(RefreshFailureReason reason)
        {
            return reason switch
            {
                RefreshFailureReason.TokenNotFound => OAuthTokenFailureReason.RefreshTokenNotFound,
                RefreshFailureReason.TokenExpired => OAuthTokenFailureReason.RefreshTokenExpired,
                RefreshFailureReason.TokenInvalidated => OAuthTokenFailureReason.RefreshTokenInvalidated,
                RefreshFailureReason.TheftDetected => OAuthTokenFailureReason.RefreshTokenReused,
                RefreshFailureReason.DeniedByResolver => OAuthTokenFailureReason.DeniedByHandler,
                RefreshFailureReason.ResolverError => OAuthTokenFailureReason.HandlerError,
                _ => throw new ArgumentOutOfRangeException(nameof(reason), reason, "Not a refresh failure the token endpoint expects."),
            };
        }
    }
}
