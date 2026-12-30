namespace EasyReasy.Commands
{
    /// <summary>
    /// A file a command answers with beside its JSON, for a caller that reads it from the answer rather than from a disk. Only a
    /// tool call carries one, so the command is <see cref="CommandOffer.ToolOnly"/>.
    /// </summary>
    /// <param name="Name">The file's name.</param>
    /// <param name="ContentType">What the file is.</param>
    /// <param name="Content">The file's bytes.</param>
    public sealed record CommandFile(string Name, string ContentType, byte[] Content);
}
