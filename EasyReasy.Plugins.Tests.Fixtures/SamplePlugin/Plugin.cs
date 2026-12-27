using EasyReasy.EnvironmentVariables;
using Microsoft.Extensions.DependencyInjection;
using SampleContract;

namespace SamplePlugin
{
    /// <summary>
    /// Registers <see cref="PluginGreeting"/> and a note, <see cref="NeedyService"/> too if its folder holds a file called
    /// <c>add-needy-service</c>, then throws if it holds one called <c>fail-registration</c>.
    /// </summary>
    public sealed class Plugin : ISamplePlugin
    {
        public void Configure(ISamplePluginBuilder builder)
        {
            builder.Services.AddSingleton(new PluginGreeting(typeof(VariableName).Assembly.GetName().Version!.ToString()));
            builder.AddNote("hello");

            // As a plugin that calls out would; it adds to registrations the host has made already.
            builder.Services.AddHttpClient("sample-plugin");

            // Its controllers again, as a plugin may; the host adds them itself.
            builder.Services.AddControllers().AddApplicationPart(typeof(Plugin).Assembly);

            if (HasFile("add-needy-service"))
            {
                builder.Services.AddSingleton<NeedyService>();
            }

            if (HasFile("fail-registration"))
            {
                throw new InvalidOperationException("It was told to fail.");
            }
        }

        private static bool HasFile(string name)
        {
            return File.Exists(Path.Combine(Path.GetDirectoryName(typeof(Plugin).Assembly.Location)!, name));
        }
    }
}
