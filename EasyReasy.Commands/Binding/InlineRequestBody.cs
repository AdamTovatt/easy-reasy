namespace EasyReasy.Commands
{
    /// <summary>
    /// A body given in the call itself.
    /// </summary>
    internal sealed class InlineRequestBody : IRequestBodySource
    {
        private readonly string _json;

        public InlineRequestBody(string json)
        {
            _json = json;
        }

        public RequestBody Read()
        {
            return new RequestBody(_json, RequestBodyOrigin.Inline);
        }
    }
}
