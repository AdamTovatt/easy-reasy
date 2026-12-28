using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SampleContract;

namespace SamplePlugin
{
    /// <summary>What <see cref="InheritingController"/> gets its attributes from: one for the controller and one for its action.</summary>
    [OpenToAnyone]
    public abstract class InheritedController : ControllerBase
    {
        [AllowAnonymous]
        public abstract IActionResult Inheriting();
    }
}
