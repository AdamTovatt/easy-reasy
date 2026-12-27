namespace SampleContract
{
    /// <summary>An action, or every one of a controller, that the host lets anyone call.</summary>
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    public sealed class OpenToAnyoneAttribute : Attribute
    {
    }
}
