namespace EasyReasy.Auth.Tests
{
    /// <summary>
    /// What answers <see cref="HostedOAuthServer"/>'s client ID metadata document fetches.
    /// </summary>
    public enum HostedOAuthServerMetadataDocuments
    {
        /// <summary>
        /// <see cref="HostedOAuthServer.MetadataDocuments"/>, which serves what a test put there.
        /// </summary>
        Served,

        /// <summary>
        /// <see cref="StallingMetadataDocumentHandler"/>: a 200 at once and a body that never arrives.
        /// </summary>
        Stalling,

        /// <summary>
        /// The package's own fetch, with its public-address guard, as a deployed app has it.
        /// </summary>
        Real,
    }
}
