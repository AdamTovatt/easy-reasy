using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace EasyReasy.Auth.Tests
{
    [TestClass]
    public class BrowserSessionRefreshResultTests
    {
        [TestMethod]
        public void Refreshed_Always_SucceedsWithTheSessionAndAnswers200WithIt()
        {
            BrowserSessionResponse session = new BrowserSessionResponse(new AuthResponse("access-1", "2026-03-01T13:00:00Z"));

            BrowserSessionRefreshResult result = BrowserSessionRefreshResult.Refreshed(session);

            Assert.IsTrue(result.Success);
            Assert.AreEqual(BrowserSessionRefreshStatus.Refreshed, result.Status);
            Assert.AreSame(session, ((Ok<BrowserSessionResponse?>)result.ToHttpResult()).Value);
        }

        [TestMethod]
        public void RequestRefused_Always_FailsWithoutASessionOrRefusalAndAnswers403()
        {
            BrowserSessionRefreshResult result = BrowserSessionRefreshResult.RequestRefused();

            Assert.IsFalse(result.Success);
            Assert.AreEqual(BrowserSessionRefreshStatus.RequestRefused, result.Status);
            Assert.IsNull(result.Session);
            Assert.IsNull(result.Refusal);
            Assert.AreEqual(StatusCodes.Status403Forbidden, ((IStatusCodeHttpResult)result.ToHttpResult()).StatusCode);
        }

        [TestMethod]
        public void NoSession_Always_FailsWithoutASessionOrRefusalAndAnswers400()
        {
            BrowserSessionRefreshResult result = BrowserSessionRefreshResult.NoSession();

            Assert.IsFalse(result.Success);
            Assert.AreEqual(BrowserSessionRefreshStatus.NoSession, result.Status);
            Assert.IsNull(result.Session);
            Assert.IsNull(result.Refusal);
            Assert.AreEqual(StatusCodes.Status400BadRequest, ((IStatusCodeHttpResult)result.ToHttpResult()).StatusCode);
        }

        [TestMethod]
        public void RefreshRefused_WithoutAReason_AnswersABare401()
        {
            BrowserSessionRefreshResult result = BrowserSessionRefreshResult.RefreshRefused(RefreshResult.Failed(RefreshFailureReason.DeniedByResolver));

            Assert.IsFalse(result.Success);
            Assert.AreEqual(BrowserSessionRefreshStatus.RefreshRefused, result.Status);
            Assert.IsNull(result.Refusal);
            Assert.IsInstanceOfType<UnauthorizedHttpResult>(result.ToHttpResult());
        }

        [TestMethod]
        public void RefreshRefused_DeniedWithAReason_ExposesItAndAnswers401ProblemDetailsCarryingIt()
        {
            RefreshRefusal refusal = new RefreshRefusal("session_idle");

            BrowserSessionRefreshResult result = BrowserSessionRefreshResult.RefreshRefused(RefreshResult.Denied(refusal));

            Assert.AreSame(refusal, result.Refusal);
            ProblemHttpResult problem = (ProblemHttpResult)result.ToHttpResult();
            Assert.AreEqual(StatusCodes.Status401Unauthorized, problem.StatusCode);
            Assert.AreEqual("session_idle", problem.ProblemDetails.Extensions["reason"]);
        }
    }
}
