using EasyReasy.Auth.OpenIdConnect;
using Microsoft.AspNetCore.Http;
using System.Diagnostics;

namespace EasyReasy.Auth.Microsoft
{
    /// <summary>
    /// The registered <see cref="IMicrosoftAuthService"/>: the shared OpenID Connect code flow with the app registration
    /// as a provider per tenant segment, and the Entra rules on top: work and school accounts only, the flow's tenant,
    /// the allowed tenants, an authentication context through <c>acrs</c>, and the <c>tid</c> plus <c>oid</c> identity.
    /// </summary>
    /// <remarks>
    /// Scoped, so the application's store may be scoped; the flow and the resolver it wraps are built once, at
    /// registration.
    /// </remarks>
    internal sealed class MicrosoftAuthService : IMicrosoftAuthService
    {
        private readonly OpenIdConnectCodeFlow _flow;
        private readonly MicrosoftProviderResolver _resolver;
        private readonly IReadOnlySet<Guid> _allowedTenantIds;
        private readonly ICompletedFlowStore _completedFlows;

        /// <summary>
        /// Initializes a new instance of the <see cref="MicrosoftAuthService"/> class.
        /// </summary>
        /// <param name="flow">The package's own flow, under its own state key.</param>
        /// <param name="resolver">The app registration as a provider per tenant segment.</param>
        /// <param name="allowedTenantIds">The tenants whose accounts are accepted, or empty for any work or school
        /// tenant.</param>
        /// <param name="completedFlows">The application's store of completed flows.</param>
        public MicrosoftAuthService(OpenIdConnectCodeFlow flow, MicrosoftProviderResolver resolver, IReadOnlySet<Guid> allowedTenantIds, ICompletedFlowStore completedFlows)
        {
            _flow = flow;
            _resolver = resolver;
            _allowedTenantIds = allowedTenantIds;
            _completedFlows = completedFlows;
        }

        /// <inheritdoc />
        public async Task<OpenIdConnectAuthBeginResult> BeginAsync(MicrosoftAuthBeginRequest request, HttpContext httpContext, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(request);
            ArgumentNullException.ThrowIfNull(httpContext);
            ValidateEntraRules(request);

            OpenIdConnectAuthBeginRequest flowRequest = new OpenIdConnectAuthBeginRequest
            {
                ProviderKey = MicrosoftAuthority.GetTenantSegment(request.TenantId),
                RedirectUri = request.RedirectUri,
                CallerBinding = request.CallerBinding,
                ForceAuthentication = request.ForceAuthentication,
                Prompt = request.Prompt,
                Nonce = request.Nonce,
                LoginHint = request.LoginHint,
                MaxAuthenticationAge = request.MaxAuthenticationAge,
                RequiredClaimValues = MicrosoftAuthenticationContextRule.ToRequiredClaims(request.RequiredAuthenticationContextId),
            };

            return await _flow.BeginAsync(flowRequest, _resolver, httpContext, cancellationToken)
                ?? throw new UnreachableException("Every tenant segment resolves to a provider.");
        }

        /// <inheritdoc />
        public async Task<MicrosoftAuthCompletionResult> CompleteAsync(OpenIdConnectAuthorizationResponse response, string expectedCallerBinding, HttpContext httpContext, CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(response);
            ArgumentNullException.ThrowIfNull(expectedCallerBinding);
            ArgumentNullException.ThrowIfNull(httpContext);

            // The flow runs the rules once the token has validated, so this is null only when it did not.
            MicrosoftUserInfo? userInfo = null;
            OpenIdConnectCodeFlowResult<MicrosoftAuthCompletionResult> result = await _flow.CompleteAsync(
                response,
                expectedCallerBinding,
                _resolver,
                token =>
                {
                    userInfo = ReadIdentity(token);
                    return CheckAccount(userInfo, MicrosoftAuthority.GetRequiredTenantId(token.ProviderKey));
                },
                _completedFlows,
                httpContext,
                cancellationToken);
            if (result.ProviderRefusal != null)
            {
                return result.ProviderRefusal;
            }

            if (result.Success && userInfo != null)
            {
                return MicrosoftAuthCompletionResult.Succeeded(userInfo, result.IdToken, result.IdTokenSigningKey, result.BeganAt.Value);
            }

            OpenIdConnectAuthFailureReason reason = result.FailureReason
                ?? throw new UnreachableException("A result that is neither a success nor this package's refusal has the flow's reason.");
            // Expiry while completing is a failure of the flow, reported without the account that was read.
            if (userInfo == null || result.UserInfo == null)
            {
                return MicrosoftAuthCompletionResult.Failed(reason);
            }

            // A refusal of the authentication context is the context's own Entra reason; every other rule's refusal passes
            // through as the flow gave it.
            return MicrosoftAuthenticationContextRule.IsRefusalOfTheContext(reason)
                ? MicrosoftAuthCompletionResult.Refused(MicrosoftAuthFailureReason.MissingAuthenticationContext, userInfo)
                : MicrosoftAuthCompletionResult.Refused(reason, userInfo);
        }

        /// <summary>
        /// This package's rules in the shared flow: an account whose <c>tid</c> and <c>oid</c> can be read, then the tenant
        /// rules. The flow runs them before its own, so a refused account is reported for its tenant first, and before it
        /// claims the flow, so a refused account leaves the flow to be completed with another.
        /// </summary>
        /// <returns>The refusal, or null to accept the account.</returns>
        private OpenIdConnectProviderRefusal<MicrosoftAuthCompletionResult>? CheckAccount(MicrosoftUserInfo? userInfo, Guid? requiredTenantId)
        {
            if (userInfo == null)
            {
                return new OpenIdConnectProviderRefusal<MicrosoftAuthCompletionResult>(
                    MicrosoftAuthCompletionResult.Failed(OpenIdConnectAuthFailureReason.InvalidToken), allowsAnotherAccount: false);
            }

            return CheckTenantRules(userInfo, requiredTenantId) is MicrosoftAuthFailureReason reason
                ? new OpenIdConnectProviderRefusal<MicrosoftAuthCompletionResult>(MicrosoftAuthCompletionResult.Refused(reason, userInfo), allowsAnotherAccount: true)
                : null;
        }

        /// <summary>
        /// The rules for a genuine account's tenant: no personal account, the flow's tenant, and the allowed tenants.
        /// </summary>
        private MicrosoftAuthFailureReason? CheckTenantRules(MicrosoftUserInfo userInfo, Guid? requiredTenantId)
        {
            if (userInfo.TenantId == MicrosoftAuthority.PersonalAccountsTenantId)
            {
                return MicrosoftAuthFailureReason.PersonalAccount;
            }

            if (requiredTenantId is Guid required && userInfo.TenantId != required)
            {
                return MicrosoftAuthFailureReason.TenantMismatch;
            }

            if (_allowedTenantIds.Count > 0 && !_allowedTenantIds.Contains(userInfo.TenantId))
            {
                return MicrosoftAuthFailureReason.TenantNotAllowed;
            }

            return null;
        }

        /// <summary>
        /// The Entra identity of a validated token: a GUID <c>tid</c> and a non-blank <c>oid</c>, or null when either is
        /// missing or malformed.
        /// </summary>
        private static MicrosoftUserInfo? ReadIdentity(OpenIdConnectUserInfo token)
        {
            if (!Guid.TryParse(token.FindClaimValue(MicrosoftAuthority.TenantClaim), out Guid tenantId))
            {
                return null;
            }

            string? objectId = token.FindClaimValue(MicrosoftAuthority.ObjectIdClaim);
            if (string.IsNullOrWhiteSpace(objectId))
            {
                return null;
            }

            return new MicrosoftUserInfo
            {
                TenantId = tenantId,
                ObjectId = objectId,
                AuthenticationTime = token.AuthenticationTime,
                Nonce = token.Nonce,
                PreferredUsername = token.FindClaimValue(MicrosoftAuthority.PreferredUsernameClaim),
                Name = token.Name,
                AuthenticationMethods = token.AuthenticationMethods,
                AuthenticationContextIds = token.GetClaimValues(MicrosoftAuthority.AuthenticationContextClaim),
            };
        }

        private static void ValidateEntraRules(MicrosoftAuthBeginRequest request)
        {
            List<string> errors = new List<string>();

            if (request.TenantId == MicrosoftAuthority.PersonalAccountsTenantId)
            {
                errors.Add("The tenant id is the personal Microsoft accounts tenant, whose accounts are always refused.");
            }

            if (request.RequiredAuthenticationContextId != null && string.IsNullOrWhiteSpace(request.RequiredAuthenticationContextId))
            {
                errors.Add($"{nameof(MicrosoftAuthBeginRequest.RequiredAuthenticationContextId)} must be null or non-blank.");
            }

            if (errors.Count > 0)
            {
                throw new ArgumentException($"Invalid {nameof(MicrosoftAuthBeginRequest)}:\n{string.Join("\n", errors)}", nameof(request));
            }
        }
    }
}
