using Microsoft.AspNetCore.Mvc;

namespace SamplePlugin
{
    /// <summary>Declares nothing of who may call it itself.</summary>
    public sealed class InheritingController : InheritedController
    {
        [HttpGet("inheriting")]
        public override IActionResult Inheriting()
        {
            return Ok("inheriting");
        }
    }
}
