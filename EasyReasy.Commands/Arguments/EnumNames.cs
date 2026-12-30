using System.Reflection;
using System.Runtime.Serialization;

namespace EasyReasy.Commands
{
    /// <summary>
    /// How an enum's values are spelled to a caller: by the member's <see cref="EnumMemberAttribute"/>, which API client
    /// generators put there with the API's own spelling, else by its name. The one place the spelling is looked up, for reading
    /// an argument and for naming a value in a message alike.
    /// </summary>
    public static class EnumNames
    {
        /// <summary>
        /// The spelling of <paramref name="value"/>.
        /// </summary>
        /// <param name="value">The value.</param>
        /// <returns>The spelling.</returns>
        public static string Of(Enum value)
        {
            return SpellingOf(value.GetType(), value.ToString());
        }

        /// <summary>
        /// Every value of <typeparamref name="TEnum"/> by its spelling, in the order of their numbers.
        /// </summary>
        /// <typeparam name="TEnum">The enum.</typeparam>
        /// <returns>The values by spelling.</returns>
        public static IReadOnlyDictionary<string, TEnum> ByName<TEnum>()
            where TEnum : struct, Enum
        {
            return Enum.GetNames<TEnum>().ToDictionary(name => SpellingOf(typeof(TEnum), name), Enum.Parse<TEnum>, StringComparer.Ordinal);
        }

        private static string SpellingOf(Type type, string member)
        {
            return type.GetField(member)?.GetCustomAttribute<EnumMemberAttribute>()?.Value ?? member;
        }
    }
}
