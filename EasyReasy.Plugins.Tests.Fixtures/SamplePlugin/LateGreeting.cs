using Microsoft.AspNetCore.Mvc;

namespace SamplePlugin
{
    /// <summary>No controller to MVC, by its name and base, until a host says it is one.</summary>
    [Route("late")]
    public sealed class LateGreeting
    {
        [HttpGet]
        public string Greet()
        {
            return "late";
        }
    }
}
