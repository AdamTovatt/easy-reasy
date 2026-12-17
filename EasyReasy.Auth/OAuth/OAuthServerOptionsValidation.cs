namespace EasyReasy.Auth
{
    /// <summary>
    /// What <see cref="OAuthServerOptions.Validate"/> found: every problem, and the parsed URLs when there is none.
    /// </summary>
    /// <param name="Problems">One message per problem; empty when the options are valid.</param>
    /// <param name="Urls">The parsed URLs, or null when there is a problem.</param>
    internal sealed record OAuthServerOptionsValidation(IReadOnlyList<string> Problems, OAuthServerUrls? Urls);
}
