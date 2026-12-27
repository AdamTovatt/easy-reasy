using Microsoft.Extensions.DependencyInjection;

namespace EasyReasy.Plugins
{
    /// <summary>Whether services can be made, which a host in Development looks at as it starts, and stops when one cannot.</summary>
    internal static class ServiceValidation
    {
        /// <summary>
        /// Refuses a plugin when one of <paramref name="withPlugin"/> cannot be made that is not among those of
        /// <paramref name="hostServices"/> that cannot either: a host may register what its own services need, such as the
        /// catalog of plugins, only once the plugins are loaded.
        /// </summary>
        /// <exception cref="PluginRefusedException">One cannot be made because of the plugin.</exception>
        public static void Try(IServiceCollection hostServices, IServiceCollection withPlugin)
        {
            IReadOnlyList<Exception> failures = FailuresOf(withPlugin);
            if (failures.Count == 0)
            {
                return;
            }

            // The message names the service, its lifetime and its implementation, and why.
            HashSet<string> already = FailuresOf(hostServices).Select(failure => failure.Message).ToHashSet(StringComparer.Ordinal);
            Exception? added = failures.FirstOrDefault(failure => !already.Contains(failure.Message));
            if (added != null)
            {
                throw new PluginRefusedException($"One of its services cannot be made: {(added.InnerException ?? added).Message}", added);
            }
        }

        private static IReadOnlyList<Exception> FailuresOf(IServiceCollection services)
        {
            try
            {
                using ServiceProvider provider = services.BuildServiceProvider(new ServiceProviderOptions { ValidateOnBuild = true, ValidateScopes = true });
                return [];
            }
            catch (AggregateException exception)
            {
                return exception.InnerExceptions;
            }
        }
    }
}
