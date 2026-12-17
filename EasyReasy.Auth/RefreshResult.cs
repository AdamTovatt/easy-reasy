using Microsoft.AspNetCore.Http;
using System.Diagnostics.CodeAnalysis;

namespace EasyReasy.Auth
{
    /// <summary>
    /// Represents the result of a refresh token operation.
    /// Use the static factory methods <c>Succeeded</c>, <see cref="Failed"/> and <see cref="Denied"/> to create
    /// instances.
    /// </summary>
    public sealed class RefreshResult
    {
        /// <summary>
        /// The name of the problem details member that carries <see cref="RefreshRefusal.Reason"/>.
        /// </summary>
        internal const string ReasonMemberName = "reason";

        /// <summary>
        /// Whether the refresh operation was successful.
        /// </summary>
        [MemberNotNullWhen(true, nameof(AuthResponse), nameof(NewRefreshToken))]
        [MemberNotNullWhen(false, nameof(FailureReason))]
        public bool Success { get; }

        /// <summary>
        /// The authentication response containing the new access token and refresh token.
        /// Only populated when <see cref="Success"/> is true.
        /// </summary>
        public AuthResponse? AuthResponse { get; }

        /// <summary>
        /// The new raw refresh token issued as part of token rotation.
        /// Only populated when <see cref="Success"/> is true.
        /// </summary>
        public string? NewRefreshToken { get; }

        /// <summary>
        /// The reason the refresh operation failed.
        /// Only populated when <see cref="Success"/> is false.
        /// </summary>
        public RefreshFailureReason? FailureReason { get; }

        /// <summary>
        /// The subject identifier (user id) associated with the refresh token.
        /// Populated on success and on all failure reasons except <see cref="RefreshFailureReason.TokenNotFound"/>,
        /// which has no associated stored token.
        /// Intended to support security audit logging at the consumer site.
        /// </summary>
        public string? Subject { get; }

        /// <summary>
        /// The family identifier linking a chain of refresh tokens created by rotation.
        /// Populated on success and on all failure reasons except <see cref="RefreshFailureReason.TokenNotFound"/>,
        /// which has no associated stored token.
        /// Intended to support security audit logging at the consumer site.
        /// </summary>
        public string? FamilyId { get; }

        /// <summary>
        /// When <see cref="NewRefreshToken"/> expires, in UTC, as it was stored. The built-in
        /// <see cref="IRefreshTokenService"/> sets it on every success; the refresh-token cookie lives exactly until then.
        /// <c>null</c> on failure, and from a service that does not say, in which case the cookie reads the expiry from
        /// the store.
        /// </summary>
        public DateTime? RefreshTokenExpiresAt { get; }

        /// <summary>
        /// Why the <see cref="IRefreshClaimsResolver"/> denied the refresh, when it said so with
        /// <see cref="RefreshClaimsDecision.Deny(string)"/>; the <see cref="FailureReason"/> is then
        /// <see cref="RefreshFailureReason.DeniedByResolver"/>. <c>null</c> on success and on every other failure.
        /// </summary>
        public RefreshRefusal? Refusal { get; }

        private RefreshResult(
            bool success,
            AuthResponse? authResponse,
            string? newRefreshToken,
            RefreshFailureReason? failureReason,
            string? subject,
            string? familyId,
            DateTime? refreshTokenExpiresAt,
            RefreshRefusal? refusal)
        {
            Success = success;
            AuthResponse = authResponse;
            NewRefreshToken = newRefreshToken;
            FailureReason = failureReason;
            Subject = subject;
            FamilyId = familyId;
            RefreshTokenExpiresAt = refreshTokenExpiresAt;
            Refusal = refusal;
        }

        /// <summary>
        /// The response for this refused refresh, the one answer every refresh endpoint gives: a
        /// <c>401 Unauthorized</c> <c>application/problem+json</c> body with the code as its <c>reason</c> member when
        /// <see cref="Refusal"/> is set, and a bare <c>401 Unauthorized</c> for every other refusal, so an expired,
        /// reused or unknown token is not told apart.
        /// </summary>
        /// <remarks>
        /// The body refresh route, the cookie refresh route and <see cref="BrowserSessionRefreshResult.ToHttpResult"/>
        /// answer through it; answer through it from an endpoint of your own too. The reasoned body looks like
        /// <c>{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.2","title":"Unauthorized","status":401,"reason":"session_idle"}</c>.
        /// </remarks>
        /// <returns>The result to return from the endpoint.</returns>
        /// <exception cref="InvalidOperationException">The refresh succeeded, so there is no refusal to answer.</exception>
        public IResult ToRefusalHttpResult()
        {
            if (Success)
            {
                throw new InvalidOperationException("A successful refresh has no refusal to answer; answer it with its session instead.");
            }

            return RefusalHttpResult(Refusal);
        }

        /// <summary>
        /// The answer to a refused refresh with this <paramref name="refusal"/>, as
        /// <see cref="ToRefusalHttpResult"/> describes it; the one home of that answer.
        /// </summary>
        /// <param name="refusal">Why the resolver denied the refresh, or <c>null</c> for any refusal without a reason.</param>
        /// <returns>The result to return from the endpoint.</returns>
        internal static IResult RefusalHttpResult(RefreshRefusal? refusal)
        {
            if (refusal is null)
            {
                return Results.Unauthorized();
            }

            return Results.Problem(
                statusCode: StatusCodes.Status401Unauthorized,
                extensions: new Dictionary<string, object?> { [ReasonMemberName] = refusal.Reason });
        }

        /// <summary>
        /// Creates a successful refresh result with a new token pair.
        /// </summary>
        /// <param name="authResponse">The authentication response containing the new access token and refresh token.</param>
        /// <param name="newRefreshToken">The new raw refresh token.</param>
        /// <param name="subject">The subject identifier (user id) associated with the refresh token. Optional; defaults to <c>null</c>.</param>
        /// <param name="familyId">The family identifier linking rotated refresh tokens. Optional; defaults to <c>null</c>.</param>
        /// <returns>A successful <see cref="RefreshResult"/>.</returns>
        public static RefreshResult Succeeded(
            AuthResponse authResponse,
            string newRefreshToken,
            string? subject = null,
            string? familyId = null)
        {
            return new RefreshResult(true, authResponse, newRefreshToken, null, subject, familyId, refreshTokenExpiresAt: null, refusal: null);
        }

        /// <summary>
        /// Creates a successful refresh result with a new token pair and the new refresh token's stored expiry.
        /// </summary>
        /// <param name="authResponse">The authentication response containing the new access token and refresh token.</param>
        /// <param name="newRefreshToken">The new raw refresh token.</param>
        /// <param name="refreshTokenExpiresAt">When the new refresh token expires, in UTC, as it was stored.</param>
        /// <param name="subject">The subject identifier (user id) associated with the refresh token. Optional; defaults to <c>null</c>.</param>
        /// <param name="familyId">The family identifier linking rotated refresh tokens. Optional; defaults to <c>null</c>.</param>
        /// <returns>A successful <see cref="RefreshResult"/>.</returns>
        public static RefreshResult Succeeded(
            AuthResponse authResponse,
            string newRefreshToken,
            DateTime refreshTokenExpiresAt,
            string? subject = null,
            string? familyId = null)
        {
            return new RefreshResult(true, authResponse, newRefreshToken, null, subject, familyId, refreshTokenExpiresAt, refusal: null);
        }

        /// <summary>
        /// Creates a failed refresh result with a failure reason. A resolver's denial is built through
        /// <see cref="Denied"/> instead, which carries its <see cref="Refusal"/>.
        /// </summary>
        /// <param name="reason">The reason the refresh operation failed.</param>
        /// <param name="subject">The subject identifier (user id) associated with the refresh token, when available. Optional; defaults to <c>null</c>.</param>
        /// <param name="familyId">The family identifier linking rotated refresh tokens, when available. Optional; defaults to <c>null</c>.</param>
        /// <returns>A failed <see cref="RefreshResult"/>.</returns>
        /// <exception cref="ArgumentException">
        /// <paramref name="reason"/> is <see cref="RefreshFailureReason.DeniedByResolver"/>; use <see cref="Denied"/>.
        /// </exception>
        public static RefreshResult Failed(
            RefreshFailureReason reason,
            string? subject = null,
            string? familyId = null)
        {
            if (reason == RefreshFailureReason.DeniedByResolver)
            {
                throw new ArgumentException(
                    $"A resolver's denial is built with {nameof(RefreshResult)}.{nameof(Denied)}, which carries its refusal.",
                    nameof(reason));
            }

            return new RefreshResult(false, null, null, reason, subject, familyId, refreshTokenExpiresAt: null, refusal: null);
        }

        /// <summary>
        /// Creates the result of a refresh the <see cref="IRefreshClaimsResolver"/> denied:
        /// <see cref="FailureReason"/> is <see cref="RefreshFailureReason.DeniedByResolver"/> and <see cref="Refusal"/> is
        /// <paramref name="refusal"/>. For an <see cref="IRefreshTokenService"/> of your own, which passes on the
        /// decision's <see cref="RefreshClaimsDecision.Refusal"/>.
        /// </summary>
        /// <param name="refusal">
        /// Why the resolver denied the refresh, when it said so with <see cref="RefreshClaimsDecision.Deny(string)"/>;
        /// <c>null</c> for <see cref="RefreshClaimsDecision.Deny()"/>.
        /// </param>
        /// <param name="subject">The subject identifier (user id) associated with the refresh token, when available. Optional; defaults to <c>null</c>.</param>
        /// <param name="familyId">The family identifier linking rotated refresh tokens, when available. Optional; defaults to <c>null</c>.</param>
        /// <returns>A failed <see cref="RefreshResult"/> carrying the refusal.</returns>
        public static RefreshResult Denied(
            RefreshRefusal? refusal,
            string? subject = null,
            string? familyId = null)
        {
            return new RefreshResult(false, null, null, RefreshFailureReason.DeniedByResolver, subject, familyId, refreshTokenExpiresAt: null, refusal);
        }
    }
}
