using System.Reflection;

namespace EasyReasy.Plugins.Tests
{
    /// <summary>Which exception says why a plugin's code failed.</summary>
    [TestClass]
    public sealed class PluginFailureTests
    {
        [TestMethod]
        public void CauseOf_WrappedException_IsTheOneInside()
        {
            InvalidOperationException cause = new InvalidOperationException("Why.");

            Assert.AreSame(cause, PluginFailure.CauseOf(new TargetInvocationException(new TypeInitializationException("Type", cause))));
            Assert.AreSame(cause, PluginFailure.CauseOf(new ReflectionTypeLoadException([null], [cause, new FileNotFoundException()])));
        }

        [TestMethod]
        public void CauseOf_ExceptionThatSaysWhyItself_IsThatOne()
        {
            InvalidOperationException telling = new InvalidOperationException("Why.", new FileNotFoundException());

            Assert.AreSame(telling, PluginFailure.CauseOf(telling));
        }
    }
}
