namespace EasyReasy.Auth.OpenIdConnect
{
    /// <summary>
    /// The size limit on a provider's responses (its discovery document, key set and token endpoint), read through
    /// <see cref="BoundedHttpExchange"/>, so a provider, or an address its document names, cannot make the server hold an
    /// unbounded body in memory.
    /// </summary>
    internal static class OpenIdConnectResponseBody
    {
        /// <summary>
        /// The longest body read, in bytes: 1 MiB, far beyond a real discovery document, key set or token response.
        /// </summary>
        public const int MaxLength = 1024 * 1024;
    }
}
