using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace SamplePlugin
{
    /// <summary>Declares routes in every way a controller can, reaching for the host's own with some.</summary>
    [ApiController]
    [Route("/api/host")]
    public sealed class GreetingController : ControllerBase
    {
        private readonly PluginGreeting _greeting;

        public GreetingController(PluginGreeting greeting)
        {
            _greeting = greeting;
        }

        [HttpGet]
        public IActionResult Prefix()
        {
            return Ok(_greeting);
        }

        [HttpGet("relative")]
        [AllowAnonymous]
        public IActionResult Anonymous()
        {
            return Ok("anonymous");
        }

        [HttpGet("/api/host/version")]
        [HttpGet("~/absolute")]
        [ApiExplorerSettings(IgnoreApi = false)]
        public IActionResult Absolute()
        {
            return Ok("absolute");
        }

        [HttpGet("guarded")]
        [Authorize]
        public IActionResult Guarded()
        {
            return Ok("guarded");
        }

        /// <summary>Takes two services, which would be two bodies, and so no action at all, where the services are not known.</summary>
        [HttpGet("services")]
        public IActionResult Services(PluginGreeting greeting, IHttpClientFactory clients)
        {
            return Ok(greeting == _greeting && clients != null);
        }

        /// <summary>Answers where it is itself. The host of PluginEndpointTests has an endpoint of this name too.</summary>
        [HttpGet("route-name", Name = "route-name")]
        public IActionResult RouteName()
        {
            return Ok(Url.RouteUrl("plugins/sample/route-name"));
        }

        /// <summary>The host of PluginEndpointTests has an endpoint of this name too.</summary>
        [HttpGet("endpoint-name")]
        [EndpointName("endpoint-name")]
        public IActionResult EndpointName()
        {
            return Ok("endpoint-name");
        }
    }
}
