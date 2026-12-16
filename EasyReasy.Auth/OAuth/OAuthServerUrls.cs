namespace EasyReasy.Auth
{
    /// <summary>
    /// <see cref="OAuthServerOptions.IssuerUrl"/> and <see cref="OAuthServerOptions.Resource"/> as parsed by
    /// <see cref="OAuthServerOptions.Validate"/>, from options with no problems.
    /// </summary>
    /// <param name="Issuer">The parsed issuer.</param>
    /// <param name="Resource">The parsed resource.</param>
    internal sealed record OAuthServerUrls(Uri Issuer, Uri Resource);
}
