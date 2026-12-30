namespace SampleApplication
{
    /// <summary>
    /// What the application's command is built from.
    /// </summary>
    internal sealed class Greeter
    {
        public string Greet(string name, int times)
        {
            return string.Join(" ", Enumerable.Repeat($"Hello {name}!", times));
        }
    }
}
