namespace SamplePlugin
{
    /// <summary>A service that needs one nobody registers.</summary>
    public sealed class NeedyService
    {
        public NeedyService(IMissing missing)
        {
            _ = missing;
        }

        public interface IMissing
        {
        }
    }
}
