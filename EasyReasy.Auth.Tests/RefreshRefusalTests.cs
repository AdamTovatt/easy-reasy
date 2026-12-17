using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace EasyReasy.Auth.Tests
{
    /// <summary>
    /// A resolver's reasoned denial on its own: <see cref="RefreshRefusal"/>'s rule for the code,
    /// <see cref="RefreshClaimsDecision.Deny(string)"/> beside the bare <see cref="RefreshClaimsDecision.Deny()"/>,
    /// <see cref="RefreshResult.Denied"/>, and the one wire answer, <see cref="RefreshResult.ToRefusalHttpResult"/>.
    /// </summary>
    [TestClass]
    public class RefreshRefusalTests
    {
        [TestMethod]
        public void Constructor_Code_KeepsItAsGiven()
        {
            Assert.AreEqual("session_idle", new RefreshRefusal("session_idle").Reason);
        }

        [TestMethod]
        [DataRow("")]
        [DataRow(" ")]
        [DataRow("\t\n")]
        public void Constructor_EmptyOrWhiteSpace_Throws(string reason)
        {
            Assert.ThrowsException<ArgumentException>(() => new RefreshRefusal(reason));
        }

        [TestMethod]
        public void Constructor_Null_Throws()
        {
            Assert.ThrowsException<ArgumentNullException>(() => new RefreshRefusal(null!));
        }

        [TestMethod]
        public void Deny_WithAReason_IsDeniedAndCarriesIt()
        {
            RefreshClaimsDecision decision = RefreshClaimsDecision.Deny("account_locked");

            Assert.IsTrue(decision.IsDenied);
            Assert.AreEqual("account_locked", decision.Refusal?.Reason);
            Assert.AreEqual(0, decision.Claims.Count);
            Assert.AreEqual(0, decision.Roles.Count);
        }

        [TestMethod]
        [DataRow("")]
        [DataRow("   ")]
        public void Deny_EmptyOrWhiteSpaceReason_Throws(string reason)
        {
            Assert.ThrowsException<ArgumentException>(() => RefreshClaimsDecision.Deny(reason));
        }

        [TestMethod]
        public void Deny_WithoutAReason_CarriesNoRefusal()
        {
            Assert.IsNull(RefreshClaimsDecision.Deny().Refusal);
        }

        [TestMethod]
        public void Allow_Always_CarriesNoRefusal()
        {
            Assert.IsNull(RefreshClaimsDecision.Allow([], []).Refusal);
        }

        [TestMethod]
        public void Denied_Refusal_IsADeniedByResolverFailureCarryingIt()
        {
            RefreshRefusal refusal = new RefreshRefusal("session_idle");

            RefreshResult result = RefreshResult.Denied(refusal, subject: "user-1", familyId: "family-1");

            Assert.IsFalse(result.Success);
            Assert.AreEqual(RefreshFailureReason.DeniedByResolver, result.FailureReason);
            Assert.AreSame(refusal, result.Refusal);
            Assert.AreEqual("user-1", result.Subject);
            Assert.AreEqual("family-1", result.FamilyId);
        }

        [TestMethod]
        public void Denied_NoRefusal_IsADeniedByResolverFailureWithoutOne()
        {
            RefreshResult result = RefreshResult.Denied(refusal: null, subject: "user-1", familyId: "family-1");

            Assert.IsFalse(result.Success);
            Assert.AreEqual(RefreshFailureReason.DeniedByResolver, result.FailureReason);
            Assert.IsNull(result.Refusal);
            Assert.AreEqual("user-1", result.Subject);
            Assert.AreEqual("family-1", result.FamilyId);
        }

        [TestMethod]
        public void Failed_DeniedByResolver_ThrowsSinceADenialIsBuiltWithDenied()
        {
            Assert.ThrowsException<ArgumentException>(() => RefreshResult.Failed(RefreshFailureReason.DeniedByResolver));
        }

        [TestMethod]
        public void Failed_AnyOtherReason_CarriesNoRefusal()
        {
            Assert.IsNull(RefreshResult.Failed(RefreshFailureReason.TokenExpired).Refusal);
        }

        [TestMethod]
        public void Succeeded_Always_CarriesNoRefusal()
        {
            Assert.IsNull(RefreshResult.Succeeded(new AuthResponse("jwt", "x", "refresh"), "refresh").Refusal);
        }

        [TestMethod]
        public void ToRefusalHttpResult_DeniedWithAReason_Is401ProblemDetailsWithTheReason()
        {
            IResult answer = RefreshResult.Denied(new RefreshRefusal("session_idle")).ToRefusalHttpResult();

            ProblemHttpResult problem = (ProblemHttpResult)answer;
            Assert.AreEqual(StatusCodes.Status401Unauthorized, problem.StatusCode);
            Assert.AreEqual("application/problem+json", problem.ContentType);
            Assert.AreEqual("session_idle", problem.ProblemDetails.Extensions["reason"]);
        }

        [TestMethod]
        [DataRow(RefreshFailureReason.TokenNotFound)]
        [DataRow(RefreshFailureReason.TokenExpired)]
        [DataRow(RefreshFailureReason.TokenInvalidated)]
        [DataRow(RefreshFailureReason.TheftDetected)]
        [DataRow(RefreshFailureReason.ResolverError)]
        public void ToRefusalHttpResult_AnyOtherRefusal_IsABare401(RefreshFailureReason reason)
        {
            Assert.IsInstanceOfType<UnauthorizedHttpResult>(RefreshResult.Failed(reason).ToRefusalHttpResult());
        }

        [TestMethod]
        public void ToRefusalHttpResult_DeniedWithoutAReason_IsABare401()
        {
            Assert.IsInstanceOfType<UnauthorizedHttpResult>(RefreshResult.Denied(refusal: null).ToRefusalHttpResult());
        }

        [TestMethod]
        public void ToRefusalHttpResult_Success_Throws()
        {
            RefreshResult result = RefreshResult.Succeeded(new AuthResponse("jwt", "x", "refresh"), "refresh");

            Assert.ThrowsException<InvalidOperationException>(() => result.ToRefusalHttpResult());
        }
    }
}
