using Microsoft.Extensions.DependencyInjection;

namespace SampleContract
{
    /// <summary>What a plugin of the test host adds to it.</summary>
    public interface ISamplePluginBuilder
    {
        IServiceCollection Services { get; }

        void AddNote(string note);
    }
}
