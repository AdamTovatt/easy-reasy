using System.Diagnostics.CodeAnalysis;

namespace EasyReasy.Commands
{
    /// <summary>
    /// Converts an argument's text, answering false for text that does not fit.
    /// </summary>
    /// <typeparam name="T">What the text is converted to.</typeparam>
    /// <param name="text">The argument as given.</param>
    /// <param name="value">What it was converted to.</param>
    /// <returns>Whether the text fits.</returns>
    public delegate bool TryConvertArgument<T>(string text, [MaybeNullWhen(false)] out T value);
}
