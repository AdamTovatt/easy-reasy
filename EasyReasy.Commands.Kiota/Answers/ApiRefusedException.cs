using System.Net;

namespace EasyReasy.Commands.Kiota
{
    /// <summary>
    /// A request answered with something other than what was asked for: an unsuccessful status, or a web page the request
    /// did not accept. The message names the call without its query, the status and the API's own reason.
    /// </summary>
    /// <remarks>
    /// A remote caller reads the message only when it is the API's own refusal of the request, a 4xx it wrote. A refused
    /// credential is the host's, a 5xx is a fault whose text may tell of the server's insides, and a web page comes from
    /// something in between, so those are left to the host's log (<see cref="CommandException.IsForRemoteCaller"/>).
    /// </remarks>
    public sealed class ApiRefusedException : CommandException
    {
        private ApiRefusedException(string message, HttpStatusCode statusCode)
            : base(message)
        {
            StatusCode = statusCode;
        }

        /// <summary>
        /// The status answered with.
        /// </summary>
        public HttpStatusCode StatusCode { get; }

        internal static ApiRefusedException Unsuccessful(string call, HttpStatusCode statusCode, string body, bool isWebPage, ApiGuidance guidance)
        {
            string status = $"{(int)statusCode} {statusCode}";
            string? reason = RefusalReason.Read(body);

            string message = statusCode switch
            {
                HttpStatusCode.Unauthorized => $"The server refused {guidance.Credential} ({status}). {guidance.WhenRefused}",
                HttpStatusCode.Forbidden => $"{call} was refused ({status}): {guidance.WhenForbidden}",
                _ when reason == null => $"{call} failed ({status}).",
                _ => $"{call} failed ({status}): {reason}",
            };

            return new ApiRefusedException(message, statusCode)
            {
                IsForRemoteCaller = (int)statusCode is >= 400 and < 500
                    && statusCode is not (HttpStatusCode.Unauthorized or HttpStatusCode.ProxyAuthenticationRequired)
                    && !isWebPage,
            };
        }

        internal static ApiRefusedException NotTheApi(string call, HttpStatusCode statusCode, ApiGuidance guidance)
        {
            return new ApiRefusedException($"{call} answered with a web page instead of the API. {guidance.WhenNotTheApi}", statusCode)
            {
                IsForRemoteCaller = false,
            };
        }
    }
}
