using System.Security.Claims;

namespace EasyReasy.Auth
{
    /// <summary>
    /// The verdict returned by <see cref="IRefreshClaimsResolver.ResolveAsync"/>.
    /// Construct via the static factory methods <see cref="Allow"/>, <see cref="Deny()"/> and
    /// <see cref="Deny(string)"/>.
    /// </summary>
    public sealed class RefreshClaimsDecision
    {
        /// <summary>
        /// Whether the resolver denied the refresh outright. When <c>true</c>,
        /// <see cref="Claims"/> and <see cref="Roles"/> are empty and
        /// <see cref="RefreshTokenService"/> returns
        /// <see cref="RefreshFailureReason.DeniedByResolver"/> without consuming the stored
        /// refresh token.
        /// </summary>
        public bool IsDenied { get; }

        /// <summary>
        /// The claims to place on the new access token and the new stored refresh token when
        /// the refresh is allowed. Empty when the refresh is denied.
        /// </summary>
        public IReadOnlyList<Claim> Claims { get; }

        /// <summary>
        /// The roles to place on the new access token and the new stored refresh token when
        /// the refresh is allowed. Empty when the refresh is denied.
        /// </summary>
        public IReadOnlyList<string> Roles { get; }

        /// <summary>
        /// Why the refresh was denied, when the resolver said so with <see cref="Deny(string)"/>; <c>null</c> for an
        /// allowed refresh and for a bare <see cref="Deny()"/>.
        /// </summary>
        public RefreshRefusal? Refusal { get; }

        private RefreshClaimsDecision(bool isDenied, IReadOnlyList<Claim> claims, IReadOnlyList<string> roles, RefreshRefusal? refusal)
        {
            IsDenied = isDenied;
            Claims = claims;
            Roles = roles;
            Refusal = refusal;
        }

        /// <summary>
        /// Creates a decision that allows the refresh to proceed with the supplied claims and roles,
        /// replacing what was originally stored at login time.
        /// </summary>
        /// <param name="claims">The claims to place on the new access token and the new stored refresh token.</param>
        /// <param name="roles">The roles to place on the new access token and the new stored refresh token.</param>
        /// <returns>An allow-decision carrying the supplied claims and roles.</returns>
        public static RefreshClaimsDecision Allow(IEnumerable<Claim> claims, IEnumerable<string> roles)
        {
            ArgumentNullException.ThrowIfNull(claims);
            ArgumentNullException.ThrowIfNull(roles);
            return new RefreshClaimsDecision(false, claims.ToList(), roles.ToList(), refusal: null);
        }

        /// <summary>
        /// Creates a decision that denies the refresh. The stored refresh token is not consumed,
        /// so a subsequent legitimate refresh attempt is not affected. The refresh endpoints answer it
        /// with a bare <c>401 Unauthorized</c>, as they answer an expired or reused token.
        /// </summary>
        /// <returns>A deny-decision.</returns>
        public static RefreshClaimsDecision Deny()
        {
            return new RefreshClaimsDecision(true, Array.Empty<Claim>(), Array.Empty<string>(), refusal: null);
        }

        /// <summary>
        /// Creates a decision that denies the refresh and says why, so the client can tell the user. The stored
        /// refresh token is not consumed, as for <see cref="Deny()"/>. The refresh endpoints answer it through
        /// <see cref="RefreshResult.ToRefusalHttpResult"/>, and it counts toward the brute-force delay as any refused
        /// refresh does. The OAuth server's token endpoint answers it as any refused refresh, since RFC 6749 fixes the
        /// format of its errors, and passes the reason to its audit record as
        /// <see cref="OAuthTokenResult.Refusal"/>.
        /// </summary>
        /// <param name="reason">A stable code your application chooses, such as <c>session_idle</c>, sent to the
        /// client as it is.</param>
        /// <returns>A deny-decision carrying the reason.</returns>
        /// <exception cref="ArgumentNullException"><paramref name="reason"/> is null.</exception>
        /// <exception cref="ArgumentException"><paramref name="reason"/> is empty or only white space.</exception>
        public static RefreshClaimsDecision Deny(string reason)
        {
            return new RefreshClaimsDecision(true, Array.Empty<Claim>(), Array.Empty<string>(), new RefreshRefusal(reason));
        }
    }
}
