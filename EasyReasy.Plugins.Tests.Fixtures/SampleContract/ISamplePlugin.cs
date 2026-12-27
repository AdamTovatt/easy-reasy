namespace SampleContract
{
    /// <summary>The entry interface of the test host's plugins.</summary>
    public interface ISamplePlugin
    {
        void Configure(ISamplePluginBuilder builder);
    }
}
