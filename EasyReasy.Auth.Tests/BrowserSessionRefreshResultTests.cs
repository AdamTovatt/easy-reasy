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
        [DataRow(BrowserSessionRefreshStatus.RequestRefused, StatusCodes.Status403Forbidden)]
        [DataRow(BrowserSessionRefreshStatus.NoSession, StatusCodes.Status400BadRequest)]
        [DataRow(BrowserSessionRefreshStatus.RefreshRefused, StatusCodes.Status401Unauthorized)]
        public void Refused_EachStatus_FailsWithoutASessionAndAnswersItsStatusCode(BrowserSessionRefreshStatus status, int expectedStatusCode)
        {
            BrowserSessionRefreshResult result = BrowserSessionRefreshResult.Refused(status);

            Assert.IsFalse(result.Success);
            Assert.IsNull(result.Session);
            Assert.AreEqual(expectedStatusCode, ((IStatusCodeHttpResult)result.ToHttpResult()).StatusCode);
        }
    }
}
