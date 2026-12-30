namespace EasyReasy.Commands
{
    /// <summary>
    /// A command's request body: the JSON as the caller wrote it, neither parsed nor checked. Decoding it is the application's,
    /// so a field that was left out can stay distinct from one set to null, and the text can be sent on as written.
    /// </summary>
    /// <param name="Json">The text, which may turn out not to be JSON.</param>
    /// <param name="Origin">Where it came from, for naming it in a refusal.</param>
    public sealed record RequestBody(string Json, RequestBodyOrigin Origin);
}
