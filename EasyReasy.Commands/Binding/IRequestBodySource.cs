namespace EasyReasy.Commands
{
    /// <summary>
    /// Reads a call's body when its turn among the arguments comes, so that an argument declared before it is refused first,
    /// whether the body is in the call or in a file.
    /// </summary>
    internal interface IRequestBodySource
    {
        RequestBody Read();
    }
}
