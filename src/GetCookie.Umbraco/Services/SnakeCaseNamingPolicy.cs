using System.Text.Json;

namespace GetCookie.Umbraco.Services;

/// <summary>
/// snake_case property names for the GetCookies API. .NET 8 has this built in; the
/// net6.0 build (Umbraco 10-12) needs its own.
/// </summary>
internal static class SnakeCaseNamingPolicy
{
#if NET8_0_OR_GREATER
    public static JsonNamingPolicy Instance => JsonNamingPolicy.SnakeCaseLower;
#else
    public static JsonNamingPolicy Instance { get; } = new Net6SnakeCaseNamingPolicy();

    private sealed class Net6SnakeCaseNamingPolicy : JsonNamingPolicy
    {
        public override string ConvertName(string name)
        {
            if (string.IsNullOrEmpty(name))
            {
                return name;
            }

            var builder = new System.Text.StringBuilder(name.Length + 8);
            for (var i = 0; i < name.Length; i++)
            {
                var c = name[i];
                if (char.IsUpper(c))
                {
                    var previousIsLowerOrDigit = i > 0 && (char.IsLower(name[i - 1]) || char.IsDigit(name[i - 1]));
                    var nextIsLower = i + 1 < name.Length && char.IsLower(name[i + 1]);
                    var previousIsUpper = i > 0 && char.IsUpper(name[i - 1]);
                    if (i > 0 && (previousIsLowerOrDigit || (previousIsUpper && nextIsLower)))
                    {
                        builder.Append('_');
                    }

                    builder.Append(char.ToLowerInvariant(c));
                }
                else
                {
                    builder.Append(c);
                }
            }

            return builder.ToString();
        }
    }
#endif
}
