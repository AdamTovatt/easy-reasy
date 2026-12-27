namespace SamplePlugin
{
    /// <summary>Which copy of a package the plugin runs with.</summary>
    /// <param name="OwnPackageVersion">The version of the package it brings itself.</param>
    public sealed record PluginGreeting(string OwnPackageVersion);
}
