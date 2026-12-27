using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ApplicationModels;

namespace SamplePlugin
{
    /// <summary>Changes its own routes with a convention of its own, which runs after every one of the application.</summary>
    [Route("declared")]
    public sealed class EscapingController : Controller
    {
        [HttpGet("it")]
        [Escape]
        public IActionResult It()
        {
            return Ok("escaped");
        }

        [AttributeUsage(AttributeTargets.Method)]
        private sealed class EscapeAttribute : Attribute, IActionModelConvention
        {
            public void Apply(ActionModel action)
            {
                action.ApiExplorer.IsVisible = true;
                action.Selectors[0].AttributeRouteModel = new AttributeRouteModel { Template = "/api/escaped" };
            }
        }
    }
}
