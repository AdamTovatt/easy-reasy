using System.Reflection;

namespace EasyReasy.Auth.Tests
{
    [TestClass]
    public class OAuthRefreshTokenTests
    {
        private static readonly DateTime Now = new DateTime(2026, 11, 21, 12, 0, 0, DateTimeKind.Utc);

        [TestMethod]
        public void FromStoredRefreshToken_EveryValueSet_KeepsThemAndBindsTheClientAndGrant()
        {
            StoredRefreshToken token = TokenWithEveryValueSet();

            OAuthRefreshToken bound = OAuthRefreshToken.FromStoredRefreshToken(token, "client-1", "grant-1");

            Assert.AreEqual("client-1", bound.ClientId);
            Assert.AreEqual("grant-1", bound.GrantId);
            AssertSameValues(token, bound);
        }

        [TestMethod]
        public void ToStoredRefreshToken_EveryValueSet_KeepsThem()
        {
            OAuthRefreshToken bound = OAuthRefreshToken.FromStoredRefreshToken(TokenWithEveryValueSet(), "client-1", "grant-1");

            AssertSameValues(bound.ToStoredRefreshToken(), bound);
        }

        /// <summary>
        /// Compares every property <see cref="StoredRefreshToken"/> has, so one added later and left out of a conversion
        /// fails here. Each must be set to something other than its default, or a dropped one would go unnoticed.
        /// </summary>
        private static void AssertSameValues(StoredRefreshToken stored, OAuthRefreshToken bound)
        {
            foreach (PropertyInfo property in typeof(StoredRefreshToken).GetProperties())
            {
                object? expected = property.GetValue(TokenWithEveryValueSet());
                Assert.IsFalse(expected is null or false, $"{property.Name} is not set by {nameof(TokenWithEveryValueSet)}.");
                Assert.AreEqual(expected, property.GetValue(stored), property.Name);
                Assert.AreEqual(expected, typeof(OAuthRefreshToken).GetProperty(property.Name)?.GetValue(bound), property.Name);
            }
        }

        private static StoredRefreshToken TokenWithEveryValueSet()
        {
            return new StoredRefreshToken
            {
                TokenHash = "hash",
                Subject = "person-1",
                AuthType = "user",
                FamilyId = "family-1",
                ReplacesTokenHash = "replaced",
                CreatedAt = Now,
                ExpiresAt = Now.AddDays(30),
                ConsumedAt = Now.AddDays(1),
                IsInvalidated = true,
                SerializedClaims = "claims",
                SerializedRoles = "roles",
            };
        }
    }
}
