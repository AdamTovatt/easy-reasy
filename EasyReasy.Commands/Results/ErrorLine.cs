using System.Text.RegularExpressions;

namespace EasyReasy.Commands
{
    /// <summary>
    /// The one line a failed command is reported as, telling a command's own diagnosis, an unreachable server and a failure nobody
    /// anticipated apart. It carries the full message: a CLI prints it, and a tool's host logs it.
    /// </summary>
    public static class ErrorLine
    {
        private static readonly Regex LineBreak = new Regex(@"\s*[\r\n]+\s*");

        /// <summary>
        /// Describes <paramref name="exception"/>.
        /// </summary>
        /// <param name="exception">What ended the command.</param>
        /// <returns>The line.</returns>
        public static string For(Exception exception)
        {
            string description = exception switch
            {
                CommandException => $"Error: {exception.Message}",
                HttpRequestException => $"Error: could not reach the server: {exception.Message}",
                _ => $"Unexpected error: {exception.Message}",
            };

            // Always one line: a reason a server wrote can span several, and whoever reads the error takes its first line for
            // the whole of it.
            return LineBreak.Replace(description, " ");
        }
    }
}
