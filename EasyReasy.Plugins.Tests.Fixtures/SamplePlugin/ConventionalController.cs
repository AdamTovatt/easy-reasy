using Microsoft.AspNetCore.Mvc;

namespace SamplePlugin
{
    /// <summary>One action with a route of its own, and one with none, which only a conventional route of the host's would reach.</summary>
    public sealed class ConventionalController : Controller
    {
        [HttpGet("bare")]
        public IActionResult Bare()
        {
            return Ok("bare");
        }

        public IActionResult Unrouted()
        {
            return Ok("unrouted");
        }
    }
}
