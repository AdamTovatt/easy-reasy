namespace EasyReasy.Plugins
{
    /// <summary>A folder whose plugin was not loaded. The id, name and version are null where its <c>plugin.json</c> does not say.</summary>
    public sealed record SkippedPlugin
    {
        /// <summary>Its folder's full path, links resolved.</summary>
        public required string Folder { get; init; }

        /// <summary>Its id.</summary>
        public required string? Id { get; init; }

        /// <summary>What people call it.</summary>
        public required string? Name { get; init; }

        /// <summary>Its version.</summary>
        public required string? Version { get; init; }

        /// <summary>Why it was not loaded, as a sentence.</summary>
        public required string Reason { get; init; }
    }
}
