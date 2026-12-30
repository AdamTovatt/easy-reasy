namespace EasyReasy.Auth.Testing
{
    /// <summary>
    /// Thrown by <see cref="StoreContract"/> when a store breaks the contract EasyReasy.Auth relies on. The message lists
    /// every rule found broken, so they can be fixed at once.
    /// </summary>
    public sealed class StoreContractException : Exception
    {
        /// <summary>
        /// Initializes the exception.
        /// </summary>
        /// <param name="failures">The rules the store broke, one sentence each.</param>
        public StoreContractException(IReadOnlyList<string> failures)
            : base("The store breaks the contract EasyReasy.Auth relies on:" + string.Concat(failures.Select(failure => Environment.NewLine + "- " + failure)))
        {
            Failures = failures;
        }

        /// <summary>
        /// The rules the store broke, one sentence each.
        /// </summary>
        public IReadOnlyList<string> Failures { get; }
    }
}
