namespace EasyReasy.Commands
{
    /// <summary>
    /// Reads a call's body when the command asks for it, so that an argument refused before it is refused first, whether the
    /// body is in the call or in a file.
    /// </summary>
    internal interface IRequestBodySource
    {
        RequestBody Read();
    }
}
