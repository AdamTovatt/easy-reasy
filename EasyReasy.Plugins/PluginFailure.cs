using System.Reflection;

namespace EasyReasy.Plugins
{
    /// <summary>Finds what went wrong in a plugin's code.</summary>
    public static class PluginFailure
    {
        /// <summary>
        /// Unwraps <paramref name="exception"/> to the one whose message says what went wrong. Reflection wraps what a
        /// constructor or a type's initializer throws, and what keeps an assembly's types from loading, in exceptions that only
        /// say that something failed; any other exception is answered as it is.
        /// </summary>
        public static Exception CauseOf(Exception exception)
        {
            return exception switch
            {
                TargetInvocationException or TypeInitializationException when exception.InnerException is { } inner => CauseOf(inner),
                ReflectionTypeLoadException { LoaderExceptions: [{ } first, ..] } => CauseOf(first),
                _ => exception,
            };
        }
    }
}
