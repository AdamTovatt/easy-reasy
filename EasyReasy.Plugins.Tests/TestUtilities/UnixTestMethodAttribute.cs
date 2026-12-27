namespace EasyReasy.Plugins.Tests.TestUtilities
{
    /// <summary>A test that makes symbolic links or loads a Unix library, inconclusive on Windows.</summary>
    [AttributeUsage(AttributeTargets.Method)]
    public sealed class UnixTestMethodAttribute : TestMethodAttribute
    {
        public override TestResult[] Execute(ITestMethod testMethod)
        {
            return OperatingSystem.IsWindows()
                ? [new TestResult { Outcome = UnitTestOutcome.Inconclusive, TestContextMessages = "Runs on Linux and macOS." }]
                : base.Execute(testMethod);
        }
    }
}
