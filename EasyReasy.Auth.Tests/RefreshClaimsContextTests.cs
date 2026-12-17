namespace EasyReasy.Auth.Tests
{
    [TestClass]
    public class RefreshClaimsContextTests
    {
        [TestMethod]
        public void Constructor_EmptyFamilyId_Throws()
        {
            Assert.ThrowsException<ArgumentException>(() => new RefreshClaimsContext("alice", "user", "", [], [], httpContext: null));
        }

        [TestMethod]
        public void Constructor_NullFamilyId_Throws()
        {
            Assert.ThrowsException<ArgumentNullException>(() => new RefreshClaimsContext("alice", "user", null!, [], [], httpContext: null));
        }
    }
}
