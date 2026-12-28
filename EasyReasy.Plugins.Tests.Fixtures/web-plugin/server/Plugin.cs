using SampleContract;

namespace WebPlugin
{
    /// <summary>Registers a note.</summary>
    public sealed class Plugin : ISamplePlugin
    {
        public void Configure(ISamplePluginBuilder builder)
        {
            builder.AddNote("published");
        }
    }
}
