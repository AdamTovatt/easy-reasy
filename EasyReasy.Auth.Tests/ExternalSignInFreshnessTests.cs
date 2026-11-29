namespace EasyReasy.Auth.Tests
{
    /// <summary>
    /// <see cref="ExternalSignInFreshness.Check"/> refuses an authentication time ahead of the clock for any flow, then
    /// applies the max age, then a forced authentication against the time the flow began, each within the two minute
    /// clock skew only where it allows one.
    /// </summary>
    [TestClass]
    public class ExternalSignInFreshnessTests
    {
        private static readonly DateTimeOffset Now = new DateTimeOffset(2026, 3, 1, 12, 0, 0, TimeSpan.Zero);
        private static readonly DateTimeOffset BeganAt = Now.AddSeconds(-30);
        private static readonly TimeSpan MaxAge = TimeSpan.FromMinutes(5);

        [TestMethod]
        public void ClockSkewAllowance_IsTwoMinutes()
        {
            Assert.AreEqual(TimeSpan.FromMinutes(2), ExternalSignInClockSkew.Allowance);
        }

        [TestMethod]
        public void Check_NoRuleAndNoAuthenticationTime_Passes()
        {
            Assert.IsNull(Rule(forcesAuthentication: false, maxAge: null).Check(null, Clock()));
        }

        [TestMethod]
        [DataRow(120, null, DisplayName = "the clock skew ahead")]
        [DataRow(121, ExternalSignInFreshnessFailure.AheadOfClock, DisplayName = "a second beyond the clock skew ahead")]
        public void Check_NoRuleAndAnAuthenticationTimeAhead_RefusesBeyondTheSkew(int secondsAhead, ExternalSignInFreshnessFailure? expected)
        {
            Assert.AreEqual(expected, Rule(forcesAuthentication: false, maxAge: null).Check(Now.AddSeconds(secondsAhead), Clock()));
        }

        [TestMethod]
        public void Check_AheadOfTheClockWithEveryRuleBroken_IsReportedAsAheadOfClockFirst()
        {
            // Ahead of the clock it would count as no age against the max age, and as after the begin.
            Assert.AreEqual(
                ExternalSignInFreshnessFailure.AheadOfClock,
                Rule(forcesAuthentication: true, maxAge: MaxAge).Check(Now.AddHours(1), Clock()));
        }

        [TestMethod]
        public void Check_MaxAgeAndNoAuthenticationTime_IsMissingForMaxAge()
        {
            Assert.AreEqual(ExternalSignInFreshnessFailure.MissingForMaxAge, Rule(forcesAuthentication: false, maxAge: MaxAge).Check(null, Clock()));
        }

        [TestMethod]
        [DataRow(-300, null, DisplayName = "exactly the max age")]
        [DataRow(-301, ExternalSignInFreshnessFailure.Stale, DisplayName = "a second older, with no skew allowed")]
        [DataRow(60, null, DisplayName = "a minute ahead, which counts as no age")]
        public void Check_MaxAge_RefusesAnOlderAuthentication(int secondsFromNow, ExternalSignInFreshnessFailure? expected)
        {
            Assert.AreEqual(expected, Rule(forcesAuthentication: false, maxAge: MaxAge).Check(Now.AddSeconds(secondsFromNow), Clock()));
        }

        [TestMethod]
        public void Check_ForcedAuthenticationAndNoAuthenticationTime_IsMissingForForcedAuthentication()
        {
            Assert.AreEqual(ExternalSignInFreshnessFailure.MissingForForcedAuthentication, Rule(forcesAuthentication: true, maxAge: null).Check(null, Clock()));
        }

        [TestMethod]
        [DataRow(-120, null, DisplayName = "the clock skew before the flow began")]
        [DataRow(-121, ExternalSignInFreshnessFailure.BeforeBegin, DisplayName = "a second beyond the clock skew")]
        [DataRow(60, null, DisplayName = "after the flow began")]
        public void Check_ForcedAuthentication_RefusesAnAuthenticationBeforeTheBeginBeyondTheSkew(int secondsFromBegin, ExternalSignInFreshnessFailure? expected)
        {
            Assert.AreEqual(expected, Rule(forcesAuthentication: true, maxAge: null).Check(BeganAt.AddSeconds(secondsFromBegin), Clock()));
        }

        [TestMethod]
        public void Check_ForcedAuthenticationWithinTheMaxAgeButBeforeTheBegin_IsBeforeBegin()
        {
            // The re-check answered from an earlier session four minutes old: the max age holds, the begin time does not.
            Assert.AreEqual(ExternalSignInFreshnessFailure.BeforeBegin, Rule(forcesAuthentication: true, maxAge: MaxAge).Check(Now.AddMinutes(-4), Clock()));
        }

        [TestMethod]
        [DataRow(true, DisplayName = "no authentication time")]
        [DataRow(false, DisplayName = "an authentication time older than both")]
        public void Check_MaxAgeAndForcedAuthenticationBothBroken_IsReportedForTheMaxAgeFirst(bool missing)
        {
            ExternalSignInFreshnessFailure? failure = Rule(forcesAuthentication: true, maxAge: MaxAge).Check(missing ? null : Now.AddHours(-1), Clock());

            Assert.AreEqual(missing ? ExternalSignInFreshnessFailure.MissingForMaxAge : ExternalSignInFreshnessFailure.Stale, failure);
        }

        [TestMethod]
        public void Check_NullClock_Throws()
        {
            Assert.ThrowsException<ArgumentNullException>(() => Rule(forcesAuthentication: false, maxAge: null).Check(Now, null!));
        }

        private static ExternalSignInFreshness Rule(bool forcesAuthentication, TimeSpan? maxAge)
        {
            return new ExternalSignInFreshness { BeganAt = BeganAt, ForcesAuthentication = forcesAuthentication, MaxAge = maxAge };
        }

        private static FakeTimeProvider Clock()
        {
            return new FakeTimeProvider(Now);
        }
    }
}
